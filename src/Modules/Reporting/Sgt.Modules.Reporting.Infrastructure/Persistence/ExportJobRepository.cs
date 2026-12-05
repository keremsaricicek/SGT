using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Infrastructure.Persistence;

internal sealed class ExportJobRepository(ReportingDbContext db) : IExportJobRepository
{
    private readonly Dictionary<Guid, ExportJobRow> _tracked = [];

    public void Add(ExportJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        db.ExportJobs.Add(new ExportJobRow
        {
            TenantId = job.TenantId.Value, Id = job.Id, ReportCode = job.ReportCode, From = job.From, To = job.To, Format = job.Format.ToString(),
            Status = job.Status.ToString(), RequestedBy = job.RequestAudit.Actor.Value, RequestTerminal = job.RequestAudit.Terminal,
            RequestReasonCode = job.RequestAudit.Reason.Value, RequestCorrelationId = job.RequestAudit.CorrelationId, RequestedAt = job.RequestedAt,
        });
    }

    public async Task<ExportJob?> Get(TenantId tenantId, Guid jobId, CancellationToken ct)
    {
        var row = await db.ExportJobs.SingleOrDefaultAsync(j => j.TenantId == tenantId.Value && j.Id == jobId, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ExportJob.Restore(
            row.Id, new TenantId(row.TenantId), row.ReportCode, row.From, row.To, Enum.Parse<ExportFormat>(row.Format),
            new AuditContext(new UserId(row.RequestedBy), row.RequestTerminal, ReasonCode.Of(row.RequestReasonCode), row.RequestCorrelationId),
            row.RequestedAt, Enum.Parse<ExportStatus>(row.Status), row.CompletedAt, row.FileName, row.ContentType, row.Content, row.Error);
    }

    public Task<ExportJobView?> View(TenantId tenantId, Guid jobId, CancellationToken ct) =>
        db.ExportJobs.AsNoTracking()
            .Where(j => j.TenantId == tenantId.Value && j.Id == jobId)
            .Select(j => new ExportJobView(j.Id, j.ReportCode, j.From, j.To, j.Format, j.Status, j.RequestedAt, j.CompletedAt, j.Error, j.Content != null))
            .SingleOrDefaultAsync(ct);

    public void SaveResult(ExportJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var row = _tracked[job.Id];
        (row.Status, row.CompletedAt, row.FileName, row.ContentType, row.Content, row.Error) =
            (job.Status.ToString(), job.CompletedAt, job.FileName, job.ContentType, job.Content, job.Error);
    }

    public async Task<(TenantId TenantId, Guid JobId)?> ClaimNext(DateTimeOffset now, TimeSpan staleAfter, CancellationToken ct)
    {
        var (pending, running, staleBefore) = (nameof(ExportStatus.Pending), nameof(ExportStatus.Running), now - staleAfter);
        var candidate = await db.ExportJobs.AsNoTracking()
            .Where(j => j.Status == pending || (j.Status == running && j.StartedAt < staleBefore))
            .OrderBy(j => j.RequestedAt)
            .Select(j => new { j.TenantId, j.Id, j.Status })
            .FirstOrDefaultAsync(ct);
        if (candidate is null)
        {
            return null;
        }

        // Durum koşulu aynı UPDATE içinde olduğundan iki işçi aynı işi alamaz.
        var claimed = await db.ExportJobs
            .Where(j => j.TenantId == candidate.TenantId && j.Id == candidate.Id && j.Status == candidate.Status)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, running).SetProperty(j => j.StartedAt, now), ct);
        return claimed == 1 ? (new TenantId(candidate.TenantId), candidate.Id) : null;
    }

    public Task<int> PurgeContentBefore(DateTimeOffset cutoff, CancellationToken ct) =>
        db.ExportJobs.Where(j => j.Content != null && j.CompletedAt < cutoff).ExecuteUpdateAsync(s => s.SetProperty(j => j.Content, (byte[]?)null), ct);
}
