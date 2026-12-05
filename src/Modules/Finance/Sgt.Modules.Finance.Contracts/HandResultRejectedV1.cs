using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Inspector el sonucu (GamingFloor <c>PlayerChipsChangedV1</c>, Kind = Hand) oyuncu hesabına işlenemedi (Spec 019): açık "reddedildi" kaydı yazıldı, denetime düşer.
/// Kind: "Hand" (el sonucu) veya "Adjustment" (chip getirme/çekme). Status: "Retryable" (geçici neden; yeniden uygulanabilir) veya "Rejected" (kalıcı). ErrorCode: Finance hata kodu (ör. Finance.PlayerRestricted, Finance.TableInsufficient, Finance.AmountAboveCeiling). Kişisel veri yoktur.
/// </summary>
public sealed record HandResultRejectedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid RequestId,
    Guid PlayerId,
    string TableCode,
    string Currency,
    decimal ChipDelta,
    string ErrorCode,
    string Status = "Rejected",
    string Kind = "Hand") : IAuditableEvent
{
    public string Summary => $"El sonucu reddedildi: {TableCode} {ChipDelta} {Currency} ({ErrorCode})";
}
