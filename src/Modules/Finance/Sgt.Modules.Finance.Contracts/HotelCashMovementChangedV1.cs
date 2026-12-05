using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Otel folio nakit hareketi (tahsilat/depozito veya iade) Finance'te kaydedildi veya karara bağlandı. Denetime düşer.
/// Kind: Receipt | Refund. Change: Pending (açık vardiya yok ya da çekmece yetmedi), Applied (çekmeceye yazıldı, ShiftId dolu), Rejected (ErrorCode dolu).
/// Tutar ödemenin alındığı para birimindedir. Kişi bilgisi yoktur.
/// </summary>
public sealed record HotelCashMovementChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid MovementId,
    string Kind,
    Guid FolioId,
    Guid SourceId,
    string Change,
    string Currency,
    decimal Amount,
    Guid? ShiftId,
    string? ErrorCode) : IAuditableEvent
{
    public string Summary => $"Otel nakit hareketi {Kind} {MovementId}: {Change}";
}
