using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Contracts;

/// <summary>Hedef/bütçe önerisi yapıldı veya karara bağlandı (Kind: Proposed/Approved/Rejected); denetime düşer (Spec 030 KK11).</summary>
public sealed record PerformanceTargetChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ProposalId,
    string Kind,
    string Period,
    string TargetKind,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"Hedef {TargetKind} {Period} {Currency} {Amount}: {Kind}";
}

/// <summary>
/// Mobil bildirim sözleşmesi (Spec 030 KK10): AlertKind "WinTargetReached" veya "LossBudgetExceeded". Yayımlayan ve push gönderen servis ayrı iştir;
/// gün/hafta başına (tenant, dönem, tür, para birimi, tarih) tek bildirim için EventId bu birleşimden türetilmelidir.
/// </summary>
public sealed record ManagementAlertRaisedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    string AlertKind,
    string Period,
    string Currency,
    decimal Target,
    decimal Actual) : IIntegrationEvent;
