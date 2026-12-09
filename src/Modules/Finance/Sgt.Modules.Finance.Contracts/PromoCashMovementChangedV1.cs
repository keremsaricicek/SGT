using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Turnuva/free play nakit hareketi Finance'te kaydedildi veya karara bağlandı. Denetime düşer.
/// Kind: EntryFee | EntryFeeRefund | Prize | FreePlay (nakit etkisi yok). Change: Pending, Applied (çekmeceye yazıldı, ShiftId dolu; FreePlay'de vardiya yok), Rejected (ErrorCode dolu).
/// Tutar kaynak olaydaki para birimindedir. Kişi bilgisi yoktur (yalnız oyuncu kimliği).
/// </summary>
public sealed record PromoCashMovementChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid MovementId,
    string Kind,
    Guid SourceId,
    Guid? TournamentId,
    Guid PlayerId,
    string Change,
    string Currency,
    decimal Amount,
    Guid? ShiftId,
    string? ErrorCode) : IAuditableEvent
{
    public string Summary => $"Promosyon nakit hareketi {Kind} {MovementId}: {Change}";
}
