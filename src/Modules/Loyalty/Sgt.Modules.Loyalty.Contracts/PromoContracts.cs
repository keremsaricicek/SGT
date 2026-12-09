using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Contracts;

/// <summary>
/// Free play kuponunda adım oldu (Spec 077). Denetime düşer. Change: Issued, PendingApproval, Approved, Rejected, Voided.
/// </summary>
public sealed record PromoCouponChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid CouponId,
    Guid PromotionId,
    Guid PlayerId,
    string Change,
    string Currency,
    decimal Amount,
    decimal TryAmount) : IAuditableEvent
{
    public string Summary => $"Kupon {CouponId}: {Change}";
}

/// <summary>
/// Free play kuponu kullanıldı: promosyon maliyeti (nakit çıkışı değil). TryRate: kullanılan kur (1 birim = kaç TRY), TryAmount: SAKLANAN değerin TRY karşılığı.
/// Finance/Accounting promosyon gideri için tüketebilir. CouponId kaynak/idempotency anahtarıdır.
/// </summary>
public sealed record FreePlayRedeemedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid CouponId,
    Guid PromotionId,
    Guid PlayerId,
    string Currency,
    decimal Amount,
    decimal TryRate,
    decimal TryAmount) : IAuditableEvent
{
    public string Summary => $"Free play kullanıldı: kupon {CouponId} {Amount} {Currency}";
}

/// <summary>Turnuva adımı (Spec 078). Change: Defined, Started, Registered, Withdrawn, FinishRequested, FinishRejected, Finished. Denetime düşer.</summary>
public sealed record TournamentChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TournamentId,
    string Change,
    Guid? PlayerId) : IAuditableEvent
{
    public string Summary => $"Turnuva {TournamentId}: {Change}";
}

/// <summary>
/// Turnuva giriş ücreti tahsil edildi (kasa etkisi: nakit/oyuncu hesabı girişi ilgili kasa işlemiyle yapılır). Amount ≥ 0; 0 ise yayımlanmaz.
/// RegistrationId kaynak/idempotency anahtarıdır.
/// </summary>
public sealed record TournamentEntryFeeCollectedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TournamentId,
    Guid RegistrationId,
    Guid PlayerId,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"Turnuva giriş ücreti: {Amount} {Currency}";
}

/// <summary>Turnuva kaydı başlamadan geri çekildi; giriş ücreti iadesi.</summary>
public sealed record TournamentEntryFeeRefundedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TournamentId,
    Guid RegistrationId,
    Guid PlayerId,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"Turnuva giriş ücreti iadesi: {Amount} {Currency}";
}

/// <summary>Turnuva ödülü dört göz onayıyla kesinleşti (yer başına bir olay). PrizeId = turnuva + yer için deterministik anahtar.</summary>
public sealed record TournamentPrizeAwardedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TournamentId,
    int Place,
    Guid PlayerId,
    string Currency,
    decimal Amount) : IAuditableEvent
{
    public string Summary => $"Turnuva ödülü: {Place}. yer {Amount} {Currency}";
}
