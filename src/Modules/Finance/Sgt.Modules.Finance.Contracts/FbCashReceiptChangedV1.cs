using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// F&B nakit tahsilatı Finance'te kaydedildi veya karara bağlandı (Spec 033 KK3). Denetime düşer.
/// Change: Pending (açık vardiya yok), Applied (çekmeceye yazıldı), Rejected (kalıcı neden; ErrorCode dolu). ShiftId yalnız Applied'da dolu.
/// </summary>
public sealed record FbCashReceiptChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid PaymentId,
    Guid TabId,
    string Change,
    string Currency,
    decimal Amount,
    Guid? ShiftId,
    string? ErrorCode) : IAuditableEvent
{
    public string Summary => $"F&B nakit tahsilatı {PaymentId}: {Change}";
}
