using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Contracts;

/// <summary>
/// S Slot'ta denetlenecek işlem (makine tanımı, elle giriş, içe aktarma özeti, düzeltme, arıza/bakım, uyarı onayı).
/// Sayaç verisi S Plus'a ayrı olarak GamingFloor.Contracts.SlotMetersReportedV1 ile gider (tek giriş sözleşmesi).
/// </summary>
public sealed record SlotChangedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, string Kind, string Detail) : IAuditableEvent
{
    public string Summary => $"S Slot: {Kind} {Detail}".TrimEnd();
}

/// <summary>
/// El ödemesi (handpay/jackpot) dört göz onayıyla kesinleşti; Finance net tutar için bekleyen kasa ödemesi açar.
/// GrossAmount = makine ödemesi, TaxAmount = kesinti (kapalıysa 0), NetAmount = oyuncuya ödenecek. Kişisel veri yoktur (PlayerId yalnız kimlik).
/// </summary>
public sealed record HandpayApprovedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, Guid HandpayId, string AssetNumber, string Kind,
    string Currency, decimal GrossAmount, decimal TaxPercent, decimal TaxAmount, decimal NetAmount, Guid? PlayerId) : IAuditableEvent
{
    public string Summary => $"El ödemesi onaylandı: {AssetNumber} {Kind} net {NetAmount} {Currency}";
}

/// <summary>
/// Slot kumbara (bill box) sayımı kaydedildi veya ters kayıtla düzeltildi. Variance = sayılan − sayaç drop farkı; OverThreshold eşik üstü uyarı.
/// Reverses doluysa bu kayıt ilgili sayımın onaylı ters kaydıdır (tutarlar orijinalin eksisi).
/// </summary>
public sealed record SlotDropCountedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, Guid CountId, string AssetNumber, string Currency,
    decimal Counted, decimal MeterDrop, decimal Variance, bool OverThreshold, Guid? Reverses) : IAuditableEvent
{
    public string Summary => $"Slot sayımı: {AssetNumber} sayılan {Counted} {Currency}, fark {Variance}{(Reverses is null ? string.Empty : " (ters kayıt)")}";
}

/// <summary>
/// Slot oyuncu oturumu (kart çıkarıldı): oturumdaki sayaç farkları; Loyalty puanı TheoreticalWin (makine para biriminde, giren × teorik hold)
/// üzerinden mevcut kural motoruyla hesaplar. SessionId idempotency anahtarıdır.
/// </summary>
public sealed record SlotSessionEndedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, Guid SessionId, Guid PlayerId, string AssetNumber,
    string Currency, decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, decimal TheoreticalWin, DateTimeOffset StartedAt, DateTimeOffset EndedAt)
    : IAuditableEvent
{
    public string Summary => $"Slot oturumu bitti: {AssetNumber} oynanan {CoinIn} {Currency}, kazanç {CoinOut + Jackpot}";
}

/// <summary>
/// TITO bileti kasada bozdurulmak üzere istendi (Issued → RedeemPending); Finance bilet bedeli için bekleyen nakit ödemesi açar (Kind Tito).
/// TicketId idempotency/kaynak anahtarıdır. Kişisel veri yoktur.
/// </summary>
public sealed record TitoRedemptionRequestedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, Guid TicketId, string Currency, decimal Amount) : IAuditableEvent
{
    public string Summary => $"TITO bilet bozdurma istendi: {Amount} {Currency}";
}

/// <summary>
/// Progressive jackpot vuruşu dört göz onayıyla kesinleşti; bakiye seed'e döndü. AwardedAmount = ödül (bakiye − seed). Ödeme handpay akışındadır.
/// </summary>
public sealed record ProgressiveJackpotHitV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, Guid JackpotId, Guid HitId, string Code, string AssetNumber,
    string Currency, decimal AwardedAmount) : IAuditableEvent
{
    public string Summary => $"Progressive jackpot {Code} vuruldu: {AssetNumber} {AwardedAmount} {Currency}";
}
