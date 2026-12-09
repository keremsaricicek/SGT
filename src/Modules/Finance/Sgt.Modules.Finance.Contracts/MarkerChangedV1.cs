using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Marker'da istek, onay, red veya geri ödeme oldu (Spec 018 KK10). Denetime düşer.
/// Change: Requested, Approved, Rejected, Repaid. Amount: anapara. RepaymentAmount yalnız Repaid'de.
/// OutstandingAfter: o andaki kalan borç (istek ve redde 0). Oyuncu kimliği vardır; ad ve kart bilgisi yoktur.
/// </summary>
public sealed record MarkerChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid MarkerId,
    Guid PlayerId,
    string Change,
    string Currency,
    decimal Amount,
    DateOnly DueDate,
    decimal? RepaymentAmount,
    decimal OutstandingAfter,
    Guid ShiftId) : IAuditableEvent
{
    public string Summary => $"Marker {MarkerId}: {Change}";
}
