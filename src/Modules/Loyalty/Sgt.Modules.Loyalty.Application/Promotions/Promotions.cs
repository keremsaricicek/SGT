using Sgt.BuildingBlocks;
using Sgt.Modules.Identity.Contracts;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Loyalty.Application.DirectComps;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Promotions;

/// <summary>Oyuncu kısıtı, TRY kuru ve saat tek yerden (promosyon ve turnuva işlevleri paylaşır).</summary>
public sealed class PromoEligibility(IPlayerStatusQuery players, CompRateProvider rates, IClock clock)
{
    public DateTimeOffset Now => clock.UtcNow;

    public async Task<Result> PlayerCanReceiveValue(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var status = await players.GetStatus(tenantId, playerId, ct);
        if (status is null)
        {
            return LoyaltyErrors.PlayerNotFound;
        }

        return status.IsRestricted ? LoyaltyErrors.PlayerRestricted : Result.Success();
    }

    public async Task<decimal?> TryRate(TenantId tenantId, string currency, CancellationToken ct) => await rates.Rate(tenantId, currency, ct);
}

/// <summary>PromotionId istemci idempotency anahtarıdır. Ad serbest metindir: kişisel/sağlık verisi yazılmaz.</summary>
public sealed record DefinePromotionCommand(
    TenantId TenantId, Guid PromotionId, string Code, string Name, decimal Value, string Currency, DateTimeOffset ValidUntil, int TotalLimit, int PerPlayerLimit, AuditContext Audit);

public sealed class DefinePromotionHandler(IPromotionRepository promotions, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<DefinePromotionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefinePromotionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await promotions.Get(command.TenantId, command.PromotionId, ct) is { } existing)
        {
            return existing.SameDefinition(command.Code, command.Name, command.Value, command.Currency, command.ValidUntil, command.TotalLimit, command.PerPlayerLimit)
                ? existing.Id
                : LoyaltyErrors.DuplicateRequestMismatch;
        }

        var now = eligibility.Now;
        var promotion = Promotion.Define(
            command.PromotionId, command.TenantId, command.Code, command.Name, command.Value, command.Currency, command.ValidUntil, command.TotalLimit, command.PerPlayerLimit, command.Audit.Actor, now);
        if (promotion.IsFailure)
        {
            return promotion.Error;
        }

        if (await promotions.CodeExists(command.TenantId, promotion.Value.Code, ct))
        {
            return PromoErrors.CodeTaken;
        }

        promotions.Add(promotion.Value);
        outbox.Add(new LoyaltyChangedV1(Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, null, "PromotionDefined", promotion.Value.Code));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return PromoErrors.CodeTaken;
        }

        return promotion.Value.Id;
    }
}

public sealed record DecidePromotionCommand(TenantId TenantId, Guid PromotionId, bool Approve, AuditContext Audit);

/// <summary>Kampanya tanımı dört göz kararı: tanımlayan ≠ karar veren. Onaylanmamış kampanya kupon veremez.</summary>
public sealed class DecidePromotionHandler(IPromotionRepository promotions, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<DecidePromotionCommand>
{
    public async Task<Result> Handle(DecidePromotionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var promotion = await promotions.Get(command.TenantId, command.PromotionId, ct);
        if (promotion is null)
        {
            return PromoErrors.PromotionNotFound;
        }

        var now = eligibility.Now;
        var decided = promotion.DecideDefinition(command.Audit.Actor, command.Approve, now);
        if (decided.IsFailure)
        {
            return decided;
        }

        promotions.Update(promotion);
        outbox.Add(new LoyaltyChangedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, null, command.Approve ? "PromotionApproved" : "PromotionRejected", promotion.Code));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record SetPromotionActiveCommand(TenantId TenantId, Guid PromotionId, bool Active, AuditContext Audit);

public sealed class SetPromotionActiveHandler(IPromotionRepository promotions, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<SetPromotionActiveCommand>
{
    public async Task<Result> Handle(SetPromotionActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var promotion = await promotions.Get(command.TenantId, command.PromotionId, ct);
        if (promotion is null)
        {
            return PromoErrors.PromotionNotFound;
        }

        if (command.Active && promotion.Approval.Status != DecisionStatus.Approved)
        {
            return promotion.Approval.Status == DecisionStatus.Pending ? PromoErrors.PromotionNotApproved : PromoErrors.PromotionInactive;
        }

        if (!promotion.SetActive(command.Active))
        {
            return Result.Success();
        }

        promotions.Update(promotion);
        outbox.Add(new LoyaltyChangedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, eligibility.Now, command.TenantId, command.Audit, null, command.Active ? "PromotionActivated" : "PromotionDeactivated", promotion.Code));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>CouponId istemci idempotency anahtarıdır; kupon kodu sunucuda üretilir ve yanıtta döner.</summary>
public sealed record IssueCouponCommand(TenantId TenantId, Guid CouponId, Guid PromotionId, Guid PlayerId, AuditContext Audit);

public sealed record IssuedCoupon(Guid CouponId, string Code, string Status, string Currency, decimal Amount);

/// <summary>
/// Kupon verir: kısıtlı oyuncuya verilmez; kampanya aktif/süresi içinde, toplam ve oyuncu sınırı altında olmalı. Eşik üstü kupon PendingApproval kalır (dört göz).
/// Tekrar istek (aynı CouponId) aynı kuponu döner; yeniden hesaplama yok.
/// </summary>
public sealed class IssueCouponHandler(IPromotionRepository promotions, PromoEligibility eligibility, ICompPolicyStore policies, GiverDayTotals totals, ICouponCodeGenerator codes, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<IssueCouponCommand, IssuedCoupon>
{
    private const int CodeAttempts = 5;

    public async Task<Result<IssuedCoupon>> Handle(IssueCouponCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await promotions.GetCoupon(command.TenantId, command.CouponId, ct) is { } existing)
        {
            return existing.SameIssue(command.PromotionId, command.PlayerId) ? View(existing) : LoyaltyErrors.DuplicateRequestMismatch;
        }

        // Önce veren (comp ile ortak) sonra oyuncu-gün kilidi; kampanya satırı kilitten SONRA okunur (bayat xmin yok). Sıra sabit: kilitlenme olmaz.
        var day = BusinessDay.For(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(eligibility.Now, BusinessCalendar.TimeZone).DateTime));
        await totals.Lock(command.TenantId, command.Audit.Actor, day, ct);
        await promotions.LockPlayerDay(command.TenantId, command.PlayerId, day, ct);
        var promotion = await promotions.Get(command.TenantId, command.PromotionId, ct);
        if (promotion is null)
        {
            return PromoErrors.PromotionNotFound;
        }

        var player = await eligibility.PlayerCanReceiveValue(command.TenantId, command.PlayerId, ct);
        if (player.IsFailure)
        {
            return player.Error;
        }

        if (await promotions.ActiveCouponCount(command.TenantId, promotion.Id, command.PlayerId, ct) >= promotion.PerPlayerLimit)
        {
            return PromoErrors.PlayerLimitReached;
        }

        var rate = await eligibility.TryRate(command.TenantId, promotion.Value.Currency, ct);
        if (rate is null)
        {
            return LoyaltyErrors.RateMissing;
        }

        var now = eligibility.Now;
        var reserved = promotion.ReserveOne(now);
        if (reserved.IsFailure)
        {
            return reserved.Error;
        }

        string? code = null;
        for (var i = 0; i < CodeAttempts && code is null; i++)
        {
            var candidate = codes.Next();
            code = await promotions.CouponCodeExists(command.TenantId, candidate, ct) ? null : candidate;
        }

        if (code is null)
        {
            return PromoErrors.CodeGenerationFailed;
        }

        // Eşik ve günlük limit tesis politikasından (CompPolicy); parçalama (structuring) için oyuncu ve veren günlük toplamı sayılır.
        var policy = await policies.Current(command.TenantId, ct);
        var tryAmount = decimal.Round(promotion.Value.Amount * rate.Value, 2, MidpointRounding.AwayFromZero);
        if (tryAmount > policy.MaxPerComp)
        {
            return LoyaltyErrors.CompAboveCeiling;
        }

        var issuerToday = await totals.Total(command.TenantId, command.Audit.Actor, day, null, ct);
        if (issuerToday + tryAmount > policy.DailyUserLimit)
        {
            return LoyaltyErrors.CompDailyLimitExceeded;
        }

        var playerToday = await promotions.IssuedTotalTry(command.TenantId, command.PlayerId, null, day.Start, day.End, ct);
        var coupon = Coupon.Issue(command.CouponId, promotion, command.PlayerId, code, rate.Value, policy.ApprovalThreshold, playerToday, command.Audit, now);
        promotions.Update(promotion);
        promotions.AddCoupon(coupon);
        outbox.Add(Event(coupon, command.Audit, now, coupon.Status == CouponStatus.PendingApproval ? "PendingApproval" : "Issued"));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return Conflict;
        }

        return View(coupon);
    }

    internal static PromoCouponChangedV1 Event(Coupon c, AuditContext audit, DateTimeOffset at, string change) =>
        new(Guid.NewGuid(), audit.CorrelationId, at, c.TenantId, audit, c.Id, c.PromotionId, c.PlayerId, change, c.Value.Currency, c.Value.Amount, c.TryAmount);

    private static IssuedCoupon View(Coupon c) => new(c.Id, c.Code, c.Status.ToString(), c.Value.Currency, c.Value.Amount);

    private static readonly Error Conflict = new("Loyalty.Promo.Conflict", "Kampanya aynı anda değişti; isteği tekrarlayın.", ErrorKind.Conflict);
}

public sealed record DecideCouponCommand(TenantId TenantId, Guid CouponId, bool Approve, AuditContext Audit);

/// <summary>Eşik üstü kupon kararı (dört göz): onayda oyuncu kısıtı ve kampanya durumu yeniden okunur; redde kupon iptal olur ve kampanya hakkı geri verilir.</summary>
public sealed class DecideCouponHandler(IPromotionRepository promotions, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<DecideCouponCommand>
{
    public async Task<Result> Handle(DecideCouponCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var coupon = await promotions.GetCoupon(command.TenantId, command.CouponId, ct);
        if (coupon is null)
        {
            return PromoErrors.CouponNotFound;
        }

        var now = eligibility.Now;
        var promotion = await promotions.Get(command.TenantId, coupon.PromotionId, ct);
        var approve = command.Approve;
        if (approve)
        {
            var player = await eligibility.PlayerCanReceiveValue(command.TenantId, coupon.PlayerId, ct);
            if (player.IsFailure)
            {
                return player;
            }

            if (promotion is null || !promotion.IsUsable(now))
            {
                return PromoErrors.PromotionInactive;
            }
        }

        var decided = coupon.Decide(command.Audit.Actor, approve, now);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (!approve && promotion is not null)
        {
            promotion.ReleaseOne();
            promotions.Update(promotion);
        }

        promotions.UpdateCoupon(coupon);
        outbox.Add(IssueCouponHandler.Event(coupon, command.Audit, now, approve ? "Approved" : "Rejected"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>RedeemRequestId istemci idempotency anahtarıdır. Kod büyük/küçük harf ve tire fark etmez.</summary>
public sealed record RedeemCouponCommand(TenantId TenantId, Guid RedeemRequestId, string Code, AuditContext Audit);

public sealed record RedeemedCoupon(Guid CouponId, Guid PlayerId, string Currency, decimal Amount);

/// <summary>Tek seferlik kullanım. Kısıtlı oyuncu kullanamaz; kullanımda SAKLANAN değer yazılır; aynı RedeemRequestId tekrarı etkisiz.</summary>
public sealed class RedeemCouponHandler(IPromotionRepository promotions, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<RedeemCouponCommand, RedeemedCoupon>
{
    public async Task<Result<RedeemedCoupon>> Handle(RedeemCouponCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var code = Coupon.NormalizeCode(command.Code);
        var coupon = code is null ? null : await promotions.GetCouponByCode(command.TenantId, code, ct);
        if (coupon is null)
        {
            return PromoErrors.CouponNotFound;
        }

        var now = eligibility.Now;
        if (coupon.Status != CouponStatus.Redeemed)
        {
            var player = await eligibility.PlayerCanReceiveValue(command.TenantId, coupon.PlayerId, ct);
            if (player.IsFailure)
            {
                return player.Error;
            }

            // Kampanya pasife alınmış/onaysız/süresi dolmuşsa açık kupon da bozdurulamaz.
            var promotion = await promotions.Get(command.TenantId, coupon.PromotionId, ct);
            if (promotion is null || !promotion.IsUsable(now))
            {
                return PromoErrors.PromotionInactive;
            }
        }

        var redeemed = coupon.Redeem(command.RedeemRequestId, command.Audit.Actor, now);
        if (redeemed.IsFailure)
        {
            return redeemed.Error;
        }

        var result = new RedeemedCoupon(coupon.Id, coupon.PlayerId, coupon.Value.Currency, coupon.Value.Amount);
        if (!redeemed.Value)
        {
            return result;
        }

        promotions.UpdateCoupon(coupon);
        outbox.Add(new FreePlayRedeemedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, now, coupon.TenantId, command.Audit, coupon.Id, coupon.PromotionId, coupon.PlayerId,
            coupon.Value.Currency, coupon.Value.Amount, coupon.TryRate, coupon.TryAmount));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return PromoErrors.CouponAlreadyRedeemed;
        }

        return result;
    }
}

public sealed record VoidCouponCommand(TenantId TenantId, Guid CouponId, AuditContext Audit);

/// <summary>Yalnız kullanılmamış kupon iptal edilir; sebep kodu (audit.Reason) saklanır; kampanya hakkı geri verilir.</summary>
public sealed class VoidCouponHandler(IPromotionRepository promotions, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<VoidCouponCommand>
{
    public async Task<Result> Handle(VoidCouponCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var coupon = await promotions.GetCoupon(command.TenantId, command.CouponId, ct);
        if (coupon is null)
        {
            return PromoErrors.CouponNotFound;
        }

        var voided = coupon.Void(command.Audit.Reason.Value);
        if (voided.IsFailure)
        {
            return voided;
        }

        if (await promotions.Get(command.TenantId, coupon.PromotionId, ct) is { } promotion)
        {
            promotion.ReleaseOne();
            promotions.Update(promotion);
        }

        promotions.UpdateCoupon(coupon);
        outbox.Add(IssueCouponHandler.Event(coupon, command.Audit, eligibility.Now, "Voided"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record PromotionView(Guid Id, string Code, string Name, string Currency, decimal Value, DateTimeOffset ValidUntil, int TotalLimit, int PerPlayerLimit, int IssuedCount, bool IsActive, string Approval, Guid RequestedBy, string? RequestedByName);

public sealed record ListPromotionsQuery(TenantId TenantId, int Take = 100);

public sealed class ListPromotionsHandler(IPromotionRepository promotions, IUserNameQuery userNames) : IQueryHandler<ListPromotionsQuery, IReadOnlyList<PromotionView>>
{
    public async Task<IReadOnlyList<PromotionView>> Handle(ListPromotionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await promotions.List(query.TenantId, Math.Clamp(query.Take, 1, 200), ct);
        var names = await userNames.DisplayNames(query.TenantId, rows.Select(p => p.Approval.RequestedBy.Value).Distinct().ToList(), ct);
        return rows.Select(p => new PromotionView(
            p.Id, p.Code, p.Name, p.Value.Currency, p.Value.Amount, p.ValidUntil, p.TotalLimit, p.PerPlayerLimit, p.IssuedCount, p.IsActive, p.Approval.Status.ToString(),
            p.Approval.RequestedBy.Value, names.GetValueOrDefault(p.Approval.RequestedBy.Value))).ToList();
    }
}

public sealed record CouponView(Guid Id, Guid PromotionId, Guid PlayerId, string Code, string Status, string Currency, decimal Amount, DateTimeOffset ExpiresAt, DateTimeOffset IssuedAt, Guid IssuedBy, string? IssuedByName);

public sealed record CouponPage(IReadOnlyList<CouponView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed record ListCouponsQuery(TenantId TenantId, Guid? PlayerId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed class ListCouponsHandler(IPromotionRepository promotions, IUserNameQuery userNames) : IQueryHandler<ListCouponsQuery, CouponPage>
{
    private const int MaxTake = 100;

    public async Task<CouponPage> Handle(ListCouponsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        CouponStatus? status = Enum.TryParse<CouponStatus>(query.Status, true, out var s) ? s : null;
        var rows = await promotions.ListCoupons(query.TenantId, query.PlayerId, status, query.BeforeAt, query.BeforeId, take + 1, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        var names = await userNames.DisplayNames(query.TenantId, page.Select(c => c.IssuedBy.Value).Distinct().ToList(), ct);
        return new CouponPage(
            page.Select(c => new CouponView(c.Id, c.PromotionId, c.PlayerId, c.Code, c.Status.ToString(), c.Value.Currency, c.Value.Amount, c.ExpiresAt, c.IssuedAt, c.IssuedBy.Value, names.GetValueOrDefault(c.IssuedBy.Value))).ToList(),
            more ? page[^1].IssuedAt : null,
            more ? page[^1].Id : null);
    }
}
