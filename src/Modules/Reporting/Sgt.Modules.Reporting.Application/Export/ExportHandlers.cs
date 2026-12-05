using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Contracts;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Export;

public sealed record RequestExportCommand(TenantId TenantId, Guid RequestId, string ReportCode, DateOnly? From, DateOnly? To, ExportFormat Format, AuditContext Audit);

/// <summary>İstek anahtarı idempotenttir: aynı anahtar aynı işi döner, farklı filtreyle çakışma olur.</summary>
public sealed class RequestExportHandler(
    ReportCatalog catalog, IExportJobRepository jobs, IReportingOutbox outbox, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestExportCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestExportCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.IsDefined(command.Format))
        {
            return ReportingErrors.InvalidFormat;
        }

        if (catalog.Find(command.ReportCode) is null)
        {
            return ReportingErrors.ReportNotFound;
        }

        var range = ReportRange.Create(command.From, command.To, clock.LocalToday());
        if (range.IsFailure)
        {
            return range.Error;
        }

        var existing = await jobs.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.ReportCode, range.Value.From, range.Value.To, command.Format) && existing.RequestedBy == command.Audit.Actor
                ? existing.Id
                : ReportingErrors.DuplicateKeyMismatch;
        }

        var at = clock.UtcNow;
        var job = ExportJob.Request(command.RequestId, command.TenantId, command.ReportCode, range.Value.From, range.Value.To, command.Format, command.Audit, at);
        jobs.Add(job);
        outbox.Add(Audited(job, "Requested", command.Audit, at));
        await unitOfWork.Commit(ct);
        return job.Id;
    }

    internal static ReportExportedV1 Audited(ExportJob job, string kind, AuditContext audit, DateTimeOffset at) => new(
        Guid.NewGuid(), audit.CorrelationId, at, job.TenantId, audit, job.Id, kind, job.ReportCode, job.From, job.To, job.Format.ToString());
}

/// <summary>Durumu yalnız işi isteyen kullanıcı görür; başkasının işi "bulunamadı" döner.</summary>
public sealed record GetExportQuery(TenantId TenantId, UserId User, Guid JobId);

public sealed class GetExportHandler(IExportJobRepository jobs, ReportCatalog catalog, IPermissionChecker permissions) : IQueryHandler<GetExportQuery, Result<ExportJobView>>
{
    public async Task<Result<ExportJobView>> Handle(GetExportQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var job = await jobs.Get(query.TenantId, query.JobId, ct);
        if (job is null || job.RequestedBy != query.User || !await ExportAccess.StillAllowed(catalog, permissions, job, ct))
        {
            return ReportingErrors.ExportNotFound;
        }

        return new ExportJobView(job.Id, job.ReportCode, job.From, job.To, job.Format.ToString(), job.Status.ToString(), job.RequestedAt, job.CompletedAt, job.Error, job.Content is not null);
    }
}

public sealed record DownloadExportCommand(TenantId TenantId, Guid JobId, AuditContext Audit);

public sealed record ExportFile(string FileName, string ContentType, byte[] Content);

public sealed class DownloadExportHandler(
    IExportJobRepository jobs, ReportCatalog catalog, IPermissionChecker permissions, IReportingOutbox outbox, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DownloadExportCommand, ExportFile>
{
    public async Task<Result<ExportFile>> Handle(DownloadExportCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var job = await jobs.Get(command.TenantId, command.JobId, ct);
        if (job is null || job.RequestedBy != command.Audit.Actor || !await ExportAccess.StillAllowed(catalog, permissions, job, ct))
        {
            return ReportingErrors.ExportNotFound;
        }

        if (job.Status != ExportStatus.Completed)
        {
            return ReportingErrors.ExportNotReady;
        }

        if (job.Content is null)
        {
            return ReportingErrors.ExportExpired;
        }

        outbox.Add(RequestExportHandler.Audited(job, "Downloaded", command.Audit, clock.UtcNow));
        await unitOfWork.Commit(ct);
        return new ExportFile(job.FileName!, job.ContentType!, job.Content);
    }
}

public sealed record ProcessExportCommand(TenantId TenantId, Guid JobId);

/// <summary>Arka plan işçisinin çağırdığı üretim adımı: raporu kurar, biçime göre üretir, sonucu iş kaydına yazar. Hata iş kaydına yazılır.</summary>
public sealed class ProcessExportHandler(
    ReportRunner runner, ReportCatalog catalog, IPermissionChecker permissions, IEnumerable<IReportRenderer> renderers, IExportJobRepository jobs, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProcessExportCommand>
{
    public const int MaxRows = 100_000;

    public async Task<Result> Handle(ProcessExportCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var job = await jobs.Get(command.TenantId, command.JobId, ct);
        if (job is null || job.Status != ExportStatus.Running)
        {
            return ReportingErrors.ExportNotFound;
        }

        var outcome = await ExportAccess.StillAllowed(catalog, permissions, job, ct)
            ? await Produce(job, ct)
            : Result.Failure<ExportFile>(new Error("Reporting.ExportForbidden", "Bu raporu görme yetkiniz kalmadı."));
        var at = clock.UtcNow;
        _ = outcome.IsSuccess ? job.Complete(outcome.Value.FileName, outcome.Value.ContentType, outcome.Value.Content, at) : job.Fail(outcome.Error.Message, at);
        jobs.SaveResult(job);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }

    private async Task<Result<ExportFile>> Produce(ExportJob job, CancellationToken ct)
    {
        try
        {
            var table = await runner.Build(job.TenantId, job.ReportCode, job.From, job.To, ct);
            if (table.IsFailure)
            {
                return table.Error;
            }

            if (table.Value.Rows.Count > MaxRows)
            {
                return ReportingErrors.ExportTooLarge;
            }

            var rendered = renderers.Single(r => r.Format == job.Format).Render(table.Value, clock.UtcNow);
            return new ExportFile($"{job.ReportCode}_{job.From:yyyyMMdd}_{job.To:yyyyMMdd}.{rendered.Extension}", rendered.ContentType, rendered.Content);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
#pragma warning disable CA1031 // İş kaydı Failed olur; ayrıntı kullanıcıya sızdırılmaz, işçi düşmez.
        catch (Exception)
#pragma warning restore CA1031
        {
            return new Error("Reporting.ExportFailed", "Rapor üretilemedi; daha sonra yeniden deneyin.");
        }
    }
}

/// <summary>Dışa aktarım yaşam döngüsünde (durum, üretim, indirme) raporun kendi yetkisi yeniden değerlendirilir; yetki sonradan alınmışsa dosya verilmez.</summary>
internal static class ExportAccess
{
    public static async Task<bool> StillAllowed(ReportCatalog catalog, IPermissionChecker permissions, ExportJob job, CancellationToken ct)
    {
        var definition = catalog.Find(job.ReportCode);
        return definition is not null
            && await permissions.HasPermission(job.TenantId, job.RequestedBy, definition.Permission, ct);
    }
}
