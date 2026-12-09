using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Nakit comp ödemesinde onay isteği, red veya ödeme oldu (Spec 019 KK1). Denetime düşer.
/// Change: ApprovalRequested, Rejected, Paid. Amount/Currency comp tutarı, TryAmount ödeme anındaki TRY karşılığıdır (comp onayındaki kur).
/// </summary>
public sealed record CashCompPayoutChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid CompId,
    Guid PlayerId,
    string Change,
    string Currency,
    decimal Amount,
    decimal TryAmount,
    Guid ShiftId) : IAuditableEvent
{
    public string Summary => $"Nakit comp {CompId}: {Change}";
}
