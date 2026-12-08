using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Domain;

public static class PromoErrors
{
    public const int MaxNote = 500;

    public static readonly Error InvalidPromotion = new("Loyalty.Promo.Invalid", "Kod 2-30 (A-Z, 0-9, -), ad 1-100, değer > 0 (2 ondalık), adet sınırları 1-1.000.000, son kullanma gelecekte olmalı.");
    public static readonly Error CodeTaken = new("Loyalty.Promo.CodeTaken", "Bu kampanya kodu kullanımda.", ErrorKind.Conflict);
    public static readonly Error PromotionNotFound = new("Loyalty.Promo.NotFound", "Kampanya bulunamadı.", ErrorKind.NotFound);
    public static readonly Error PromotionInactive = new("Loyalty.Promo.Inactive", "Kampanya pasif veya süresi dolmuş.", ErrorKind.Conflict);
    public static readonly Error TotalLimitReached = new("Loyalty.Promo.TotalLimit", "Kampanya toplam kupon sınırına ulaştı.", ErrorKind.Conflict);
    public static readonly Error PlayerLimitReached = new("Loyalty.Promo.PlayerLimit", "Oyuncu başına kupon sınırına ulaşıldı.", ErrorKind.Conflict);
    public static readonly Error CouponNotFound = new("Loyalty.Promo.CouponNotFound", "Kupon bulunamadı.", ErrorKind.NotFound);
    public static readonly Error CouponNotUsable = new("Loyalty.Promo.CouponNotUsable", "Kupon kullanılamaz (kullanılmış, iptal, onaysız veya süresi dolmuş).", ErrorKind.Conflict);
    public static readonly Error CouponAlreadyRedeemed = new("Loyalty.Promo.AlreadyRedeemed", "Kupon başka bir istekle zaten kullanıldı.", ErrorKind.Conflict);
    public static readonly Error CouponNotVoidable = new("Loyalty.Promo.NotVoidable", "Yalnız kullanılmamış kupon iptal edilir.", ErrorKind.Conflict);
    public static readonly Error InvalidNote = new("Loyalty.Promo.InvalidNote", "Not en çok 500 karakter olmalıdır.");
    public static readonly Error PromotionNotApproved = new("Loyalty.Promo.NotApproved", "Kampanya henüz başka bir yetkili tarafından onaylanmadı.", ErrorKind.Conflict);
    public static readonly Error CodeGenerationFailed = new("Loyalty.Promo.CodeGeneration", "Kupon kodu üretilemedi; tekrar deneyin.", ErrorKind.Conflict);
}

/// <summary>
/// Promosyon kampanyası. IssuedCount, aktif (iptal/red olmayan) kupon sayısıdır; her verme/serbest bırakma kampanya satırına dokunur (xmin),
/// böylece toplam sınır eşzamanlı isteklerde aşılamaz.
/// </summary>
public sealed class Promotion
{
    public const int MaxLimit = 1_000_000;

    private Promotion(
        Guid id, TenantId tenantId, string code, string name, Money value, DateTimeOffset validUntil, int totalLimit, int perPlayerLimit, int issuedCount, bool isActive, DateTimeOffset createdAt, FourEyesDecision approval)
    {
        Approval = approval;
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        Value = value;
        ValidUntil = validUntil;
        TotalLimit = totalLimit;
        PerPlayerLimit = perPlayerLimit;
        IssuedCount = issuedCount;
        IsActive = isActive;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public Money Value { get; }

    public DateTimeOffset ValidUntil { get; }

    public int TotalLimit { get; }

    public int PerPlayerLimit { get; }

    public int IssuedCount { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Tanım dört göz onaylıdır: tanımlayan ≠ onaylayan. Onaylanana dek kampanya kupon veremez.</summary>
    public FourEyesDecision Approval { get; }

    public static Result<Promotion> Define(
        Guid id, TenantId tenantId, string? code, string? name, decimal value, string? currency, DateTimeOffset validUntil, int totalLimit, int perPlayerLimit, UserId definedBy, DateTimeOffset now)
    {
        var c = (code ?? string.Empty).Trim().ToUpperInvariant();
        var n = (name ?? string.Empty).Trim();
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (c.Length is < 2 or > 30 || !c.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '-') || n.Length is < 1 or > 100
            || value <= 0 || decimal.Round(value, 2) != value || value > 1_000_000_000m || validUntil <= now
            || totalLimit is < 1 or > MaxLimit || perPlayerLimit is < 1 or > MaxLimit || perPlayerLimit > totalLimit)
        {
            return PromoErrors.InvalidPromotion;
        }

        return SupportedCurrencies.IsSupported(cur)
            ? new Promotion(id, tenantId, c, n, Money.Of(value, cur), validUntil, totalLimit, perPlayerLimit, 0, true, now, FourEyesDecision.Request(definedBy))
            : LoyaltyErrors.UnsupportedCurrency;
    }

    public static Promotion Restore(
        Guid id, TenantId tenantId, string code, string name, Money value, DateTimeOffset validUntil, int totalLimit, int perPlayerLimit, int issuedCount, bool isActive, DateTimeOffset createdAt, FourEyesDecision approval) =>
        new(id, tenantId, code, name, value, validUntil, totalLimit, perPlayerLimit, issuedCount, isActive, createdAt, approval);

    /// <summary>Tanım kararı (dört göz). Onayda kampanya aktif kalır; redde pasife alınır ve bir daha açılamaz.</summary>
    public Result DecideDefinition(UserId by, bool approve, DateTimeOffset at)
    {
        var decided = Approval.Decide(by, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (!approve)
        {
            IsActive = false;
        }

        return Result.Success();
    }

    public bool SameDefinition(string? code, string? name, decimal value, string? currency, DateTimeOffset validUntil, int totalLimit, int perPlayerLimit)
    {
        var c = (code ?? string.Empty).Trim().ToUpperInvariant();
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        return Code == c && Name == (name ?? string.Empty).Trim() && Value.Amount == value && Value.Currency == cur && ValidUntil == validUntil
            && TotalLimit == totalLimit && PerPlayerLimit == perPlayerLimit;
    }

    public bool IsUsable(DateTimeOffset now) => IsActive && Approval.Status == DecisionStatus.Approved && now < ValidUntil;

    public Result ReserveOne(DateTimeOffset now)
    {
        if (!IsUsable(now))
        {
            return Approval.Status == DecisionStatus.Pending ? PromoErrors.PromotionNotApproved : PromoErrors.PromotionInactive;
        }

        if (IssuedCount >= TotalLimit)
        {
            return PromoErrors.TotalLimitReached;
        }

        IssuedCount++;
        return Result.Success();
    }

    public void ReleaseOne()
    {
        if (IssuedCount > 0)
        {
            IssuedCount--;
        }
    }

    public bool SetActive(bool active)
    {
        if (IsActive == active || (active && Approval.Status != DecisionStatus.Approved))
        {
            return false;
        }

        IsActive = active;
        return true;
    }
}

public enum CouponStatus
{
    PendingApproval,
    Issued,
    Redeemed,
    Voided,
}

/// <summary>
/// Free play kuponu: tekil kod, tek seferlik kullanım. Değer verme anında SAKLANIR (kampanya sonradan değişmez). Eşik üstü dört göz onaylıdır.
/// Durum geçişleri: PendingApproval → Issued | Voided; Issued → Redeemed | Voided.
/// </summary>
public sealed class Coupon
{
    private Coupon(
        Guid id, TenantId tenantId, Guid promotionId, Guid playerId, string code, Money value, decimal tryRate, decimal tryAmount, DateTimeOffset expiresAt, CouponStatus status,
        FourEyesDecision? approval, UserId issuedBy, DateTimeOffset issuedAt, Guid? redeemRequestId, DateTimeOffset? redeemedAt, UserId? redeemedBy, string? voidReason)
    {
        Id = id;
        TenantId = tenantId;
        PromotionId = promotionId;
        PlayerId = playerId;
        Code = code;
        Value = value;
        TryRate = tryRate;
        TryAmount = tryAmount;
        ExpiresAt = expiresAt;
        Status = status;
        Approval = approval;
        IssuedBy = issuedBy;
        IssuedAt = issuedAt;
        RedeemRequestId = redeemRequestId;
        RedeemedAt = redeemedAt;
        RedeemedBy = redeemedBy;
        VoidReason = voidReason;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PromotionId { get; }

    public Guid PlayerId { get; }

    public string Code { get; }

    public Money Value { get; }

    public decimal TryRate { get; }

    public decimal TryAmount { get; }

    public DateTimeOffset ExpiresAt { get; }

    public CouponStatus Status { get; private set; }

    /// <summary>Yalnız eşik üstü kuponlarda dolu.</summary>
    public FourEyesDecision? Approval { get; }

    public UserId IssuedBy { get; }

    public DateTimeOffset IssuedAt { get; }

    public Guid? RedeemRequestId { get; private set; }

    public DateTimeOffset? RedeemedAt { get; private set; }

    public UserId? RedeemedBy { get; private set; }

    public string? VoidReason { get; private set; }

    /// <summary>
    /// Onay eşiği tesis politikasından gelir (CompPolicy.ApprovalThreshold, TRY). Parçalayarak aşmayı önlemek için oyuncunun o gün aldığı
    /// kuponların toplamı da eşiğe eklenir: tek tek eşik altı olsa bile günlük toplam eşiği aşarsa dört göz ister.
    /// </summary>
    public static Coupon Issue(
        Guid id, Promotion promotion, Guid playerId, string code, decimal tryRate, decimal approvalThresholdTry, decimal playerTodayTry, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        ArgumentNullException.ThrowIfNull(audit);
        var tryAmount = decimal.Round(promotion.Value.Amount * tryRate, 2, MidpointRounding.AwayFromZero);
        var needsApproval = tryAmount > approvalThresholdTry || playerTodayTry + tryAmount > approvalThresholdTry;
        return new Coupon(
            id, promotion.TenantId, promotion.Id, playerId, code, promotion.Value, tryRate, tryAmount, promotion.ValidUntil,
            needsApproval ? CouponStatus.PendingApproval : CouponStatus.Issued, needsApproval ? FourEyesDecision.Request(audit.Actor) : null, audit.Actor, now, null, null, null, null);
    }

    public static Coupon Restore(
        Guid id, TenantId tenantId, Guid promotionId, Guid playerId, string code, Money value, decimal tryRate, decimal tryAmount, DateTimeOffset expiresAt, CouponStatus status,
        FourEyesDecision? approval, UserId issuedBy, DateTimeOffset issuedAt, Guid? redeemRequestId, DateTimeOffset? redeemedAt, UserId? redeemedBy, string? voidReason) =>
        new(id, tenantId, promotionId, playerId, code, value, tryRate, tryAmount, expiresAt, status, approval, issuedBy, issuedAt, redeemRequestId, redeemedAt, redeemedBy, voidReason);

    public static string? NormalizeCode(string? code)
    {
        var c = (code ?? string.Empty).Trim().ToUpperInvariant().Replace("-", string.Empty, StringComparison.Ordinal);
        return c.Length == 12 && c.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch)) ? c : null;
    }

    public bool SameIssue(Guid promotionId, Guid playerId) => PromotionId == promotionId && PlayerId == playerId;

    /// <summary>Dört göz kararı: onayda Issued, redde Voided (REJECTED). Yapan ≠ karar veren.</summary>
    public Result Decide(UserId by, bool approve, DateTimeOffset at)
    {
        if (Status != CouponStatus.PendingApproval || Approval is null)
        {
            return FourEyesDecision.AlreadyDecided;
        }

        var decided = Approval.Decide(by, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        Status = approve ? CouponStatus.Issued : CouponStatus.Voided;
        VoidReason = approve ? null : "REJECTED";
        return Result.Success();
    }

    public bool IsUsable(DateTimeOffset now) => Status == CouponStatus.Issued && now < ExpiresAt;

    /// <summary>Tek seferlik kullanım. Aynı RedeemRequestId ile tekrar = etkisiz başarı (false), başka istekle = hata.</summary>
    public Result<bool> Redeem(Guid requestId, UserId by, DateTimeOffset at)
    {
        if (Status == CouponStatus.Redeemed)
        {
            return RedeemRequestId == requestId ? false : PromoErrors.CouponAlreadyRedeemed;
        }

        if (!IsUsable(at))
        {
            return PromoErrors.CouponNotUsable;
        }

        Status = CouponStatus.Redeemed;
        RedeemRequestId = requestId;
        RedeemedAt = at;
        RedeemedBy = by;
        return true;
    }

    public Result Void(string reason)
    {
        if (Status is not (CouponStatus.Issued or CouponStatus.PendingApproval))
        {
            return PromoErrors.CouponNotVoidable;
        }

        Status = CouponStatus.Voided;
        VoidReason = reason;
        return Result.Success();
    }
}
