using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Kripto alımında istek, onay veya red oldu (Spec 018 KK10). Denetime düşer.
/// Change: Requested, Approved, Rejected. Rate: 1 birim kriptonun Currency karşılığı; Amount: karşılık tutarı;
/// TryEquivalent: o adımdaki TRY karşılığı (onayda yeniden okunan). Cüzdan adresi taşınmaz; oyuncu kimliği vardır.
/// </summary>
public sealed record CryptoPurchaseChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid PurchaseId,
    Guid PlayerId,
    string Change,
    string Network,
    string TxReference,
    decimal CryptoAmount,
    decimal Rate,
    string Currency,
    decimal Amount,
    decimal TryEquivalent,
    string Target,
    Guid ShiftId) : IAuditableEvent
{
    public string Summary => $"Kripto alımı {PurchaseId}: {Change}";
}
