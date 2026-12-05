using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Domain;

public enum ExportFormat
{
    Csv,
    Xlsx,
    Pdf,
}

public enum ExportStatus
{
    Pending,
    Running,
    Completed,
    Failed,
}

/// <summary>Rapor dışa aktarım işi (Spec 047). Durum yalnız davranış metotlarıyla ilerler: Pending → Running → Completed/Failed.</summary>
public sealed class ExportJob
{
    private ExportJob(
        Guid id, TenantId tenantId, string reportCode, DateOnly from, DateOnly to, ExportFormat format, AuditContext requestAudit, DateTimeOffset requestedAt,
        ExportStatus status, DateTimeOffset? completedAt, string? fileName, string? contentType, byte[]? content, string? error)
    {
        (Id, TenantId, ReportCode, From, To, Format, RequestAudit, RequestedAt) = (id, tenantId, reportCode, from, to, format, requestAudit, requestedAt);
        (Status, CompletedAt, FileName, ContentType, Content, Error) = (status, completedAt, fileName, contentType, content, error);
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string ReportCode { get; }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public ExportFormat Format { get; }

    public AuditContext RequestAudit { get; }

    public UserId RequestedBy => RequestAudit.Actor;

    public DateTimeOffset RequestedAt { get; }

    public ExportStatus Status { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public string? FileName { get; private set; }

    public string? ContentType { get; private set; }

    public byte[]? Content { get; private set; }

    public string? Error { get; private set; }

    public static ExportJob Request(Guid id, TenantId tenantId, string reportCode, DateOnly from, DateOnly to, ExportFormat format, AuditContext audit, DateTimeOffset at) =>
        new(id, tenantId, reportCode, from, to, format, audit, at, ExportStatus.Pending, null, null, null, null, null);

    public static ExportJob Restore(
        Guid id, TenantId tenantId, string reportCode, DateOnly from, DateOnly to, ExportFormat format, AuditContext audit, DateTimeOffset requestedAt,
        ExportStatus status, DateTimeOffset? completedAt, string? fileName, string? contentType, byte[]? content, string? error) =>
        new(id, tenantId, reportCode, from, to, format, audit, requestedAt, status, completedAt, fileName, contentType, content, error);

    public bool IsSameRequest(string reportCode, DateOnly from, DateOnly to, ExportFormat format) =>
        ReportCode == reportCode && From == from && To == to && Format == format;

    /// <summary>Çalışma izni depolama katmanında atomik alınır (Running); bu metot yalnız tamamlanabilirliği denetler.</summary>
    public Result Complete(string fileName, string contentType, byte[] content, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (Status != ExportStatus.Running)
        {
            return ReportingErrors.ExportNotReady;
        }

        (Status, FileName, ContentType, Content, CompletedAt) = (ExportStatus.Completed, fileName, contentType, content, at);
        return Result.Success();
    }

    public Result Fail(string error, DateTimeOffset at)
    {
        if (Status != ExportStatus.Running)
        {
            return ReportingErrors.ExportNotReady;
        }

        (Status, Error, CompletedAt) = (ExportStatus.Failed, error, at);
        return Result.Success();
    }
}
