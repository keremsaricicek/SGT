using Sgt.BuildingBlocks;

namespace Sgt.Modules.Notifications.Contracts;

/// <summary>Bildirim türleri (kapalı küme; yeni tür = yeni sabit).</summary>
public static class NotificationKinds
{
    public const string ThresholdExceeded = "THRESHOLD_EXCEEDED";
    public const string ApprovalPending = "APPROVAL_PENDING";
    public const string MeterDecrease = "METER_DECREASE";
    public const string CountVariance = "COUNT_VARIANCE";
    public const string JackpotHit = "JACKPOT_HIT";
    public const string Announcement = "ANNOUNCEMENT";
    public const string System = "SYSTEM";

    public static readonly IReadOnlyList<string> All =
        [ThresholdExceeded, ApprovalPending, MeterDecrease, CountVariance, JackpotHit, Announcement, System];
}

/// <summary>
/// Bir modül, kullanıcıya gösterilecek uygulama içi bildirim ister. Severity: Info | Warning | Critical.
/// Hedef: TargetUserId (tek kullanıcı) VEYA TargetPermission (o izne sahip herkes, ör. "loyalty.comp:approve") VEYA ikisi de boş (tesis geneli).
/// SourceKey: kaynak kaydın kimliği; (tenant, tür, SourceKey) başına tek bildirim üretilir. Başlık ≤ 120, gövde ≤ 500; kişisel veri yazılmaz.
/// </summary>
public sealed record NotificationRequestedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    string Kind,
    string Severity,
    string Title,
    string Body,
    Guid? TargetUserId,
    string? TargetPermission,
    string SourceKey) : IIntegrationEvent;

/// <summary>Elle duyuru yayımlandı; denetime düşer.</summary>
public sealed record NotificationAnnouncedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid NotificationId,
    string Severity) : IAuditableEvent
{
    public string Summary => $"Duyuru yayımlandı ({Severity})";
}
