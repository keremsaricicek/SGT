using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Loyalty.Application.DirectComps;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Application.Promotions;
using Sgt.Modules.Loyalty.Application.Tournaments;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Tests;

internal sealed class FakePromos : IPromotionRepository
{
    public List<Promotion> Promotions { get; } = [];

    public List<Coupon> Coupons { get; } = [];

    public Task<Promotion?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Promotions.FirstOrDefault(p => p.TenantId == tenantId && p.Id == id));

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Promotions.Any(p => p.TenantId == tenantId && p.Code == code));

    public Task<IReadOnlyList<Promotion>> List(TenantId tenantId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Promotion>>(Promotions.Where(p => p.TenantId == tenantId).Take(take).ToList());

    public void Add(Promotion promotion) => Promotions.Add(promotion);

    public void Update(Promotion promotion)
    {
    }

    public Task<Coupon?> GetCoupon(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Coupons.FirstOrDefault(c => c.TenantId == tenantId && c.Id == id));

    public Task<Coupon?> GetCouponByCode(TenantId tenantId, string normalizedCode, CancellationToken ct) =>
        Task.FromResult(Coupons.FirstOrDefault(c => c.TenantId == tenantId && c.Code == normalizedCode));

    public Task<bool> CouponCodeExists(TenantId tenantId, string normalizedCode, CancellationToken ct) => Task.FromResult(Coupons.Any(c => c.TenantId == tenantId && c.Code == normalizedCode));

    public Task<int> ActiveCouponCount(TenantId tenantId, Guid promotionId, Guid playerId, CancellationToken ct) =>
        Task.FromResult(Coupons.Count(c => c.TenantId == tenantId && c.PromotionId == promotionId && c.PlayerId == playerId && c.Status != CouponStatus.Voided));

    public Task<decimal> IssuedTotalTry(TenantId tenantId, Guid? playerId, Guid? issuedBy, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Task.FromResult(Coupons.Where(c => c.TenantId == tenantId && c.Status != CouponStatus.Voided && c.IssuedAt >= from && c.IssuedAt < to
            && (playerId is null || c.PlayerId == playerId) && (issuedBy is null || c.IssuedBy.Value == issuedBy)).Sum(c => c.TryAmount));

    public Task LockPlayerDay(TenantId tenantId, Guid playerId, BusinessDay day, CancellationToken ct) => Task.CompletedTask;

    public void AddCoupon(Coupon coupon) => Coupons.Add(coupon);

    public void UpdateCoupon(Coupon coupon)
    {
    }

    public Task<IReadOnlyList<Coupon>> ListCoupons(TenantId tenantId, Guid? playerId, CouponStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Coupon>>(Coupons.Where(c => c.TenantId == tenantId && (playerId is null || c.PlayerId == playerId) && (status is null || c.Status == status)).Take(take).ToList());
}

internal sealed class FakeTournaments : ITournamentRepository
{
    public List<Tournament> Items { get; } = [];

    public Task<Tournament?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(t => t.TenantId == tenantId && t.Id == id));

    public Task<IReadOnlyList<Tournament>> List(TenantId tenantId, TournamentStatus? status, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Tournament>>(Items.Where(t => t.TenantId == tenantId && (status is null || t.Status == status)).Take(take).ToList());

    public void Add(Tournament tournament) => Items.Add(tournament);

    public void Update(Tournament tournament)
    {
    }
}

internal sealed class FakeUserNames(UserId user, string name) : Sgt.Modules.Identity.Contracts.IUserNameQuery
{
    public Task<IReadOnlyDictionary<Guid, string>> DisplayNames(TenantId tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(userIds.Contains(user.Value) ? new Dictionary<Guid, string> { [user.Value] = name } : []);
}

internal sealed class FakePlayerNames : IPlayerNameQuery
{
    public Task<IReadOnlyDictionary<Guid, PlayerNameDto>> Names(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, PlayerNameDto>>(playerIds.ToDictionary(id => id, id => new PlayerNameDto($"P-{id:N}"[..10], "Ad S.")));
}

internal sealed class PromoOutbox : ILoyaltyOutbox
{
    public List<IIntegrationEvent> Events { get; } = [];

    public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
}

internal sealed class PromoUow : ILoyaltyUnitOfWork
{
    public bool ThrowConflict { get; set; }

    public Task Commit(CancellationToken ct) => ThrowConflict ? throw new ConcurrencyConflictException("x", new InvalidOperationException()) : Task.CompletedTask;

    public void Release()
    {
    }
}

internal sealed class SeqCodes : ICouponCodeGenerator
{
    private int _n;

    public string Next() => $"CODE{++_n:D8}";
}

internal sealed class PromoPlayers : IPlayerStatusQuery
{
    public HashSet<Guid> Restricted { get; } = [];

    public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        Task.FromResult<PlayerStatusDto?>(new PlayerStatusDto(playerId, "P1", Restricted.Contains(playerId)));
}

internal sealed class PromoRates : IExchangeRateQuery
{
    public Task<ExchangeRateDto?> RateAt(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct) =>
        Task.FromResult<ExchangeRateDto?>(new ExchangeRateDto(currency, 39m, 40m, at));
}

/// <summary>Doğrudan comp deposu yerine geçer: verenin o günkü comp toplamı elle verilir.</summary>
internal sealed class PromoComps : IDirectCompRepository
{
    public Dictionary<UserId, decimal> Given { get; } = [];

    public Task<DirectComp?> Get(TenantId tenantId, Guid compId, CancellationToken ct) => Task.FromResult<DirectComp?>(null);

    public void Add(DirectComp comp)
    {
    }

    public Task<decimal> CommittedTotalTry(TenantId tenantId, UserId giver, BusinessDay day, Guid? excludeCompId, CancellationToken ct) =>
        Task.FromResult(Given.GetValueOrDefault(giver));

    public Task LockGiverDay(TenantId tenantId, UserId giver, BusinessDay day, CancellationToken ct) => Task.CompletedTask;
}

internal sealed class PromoPolicies : ICompPolicyStore
{
    public CompPolicy Policy { get; set; } = CompPolicy.Create(5_000m, 500m, 10_000m).Value;

    public Task<CompPolicy> Current(TenantId tenantId, CancellationToken ct) => Task.FromResult(Policy);

    public Task<CompPolicyProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct) => Task.FromResult<CompPolicyProposal?>(null);

    public void Add(CompPolicyProposal proposal)
    {
    }

    public void Apply(TenantId tenantId, CompPolicy policy) => Policy = policy;
}

internal sealed class PromoClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
}

/// <summary>Promosyon/free play (Spec 077) ve turnuva (Spec 078).</summary>
public sealed class PromoTournamentTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));

    private readonly FakePromos _promos = new();
    private readonly FakeTournaments _tournaments = new();
    private readonly PromoOutbox _outbox = new();
    private readonly PromoUow _uow = new();
    private readonly PromoPlayers _players = new();
    private readonly PromoClock _clock = new();

    private PromoEligibility Eligibility => new(_players, new CompRateProvider(new PromoRates(), _clock), _clock);

    private static AuditContext Audit(UserId? who = null) => new(who ?? UserId.New(), "T1", ReasonCode.Of("PROMO"), Guid.NewGuid());

    private readonly PromoPolicies _policies = new();
    private readonly PromoComps _comps = new();

    private async Task<Guid> DefinePromo(decimal value = 100m, int total = 10, int perPlayer = 2, string code = "WELCOME", string currency = "TRY", bool approve = true)
    {
        var id = Guid.NewGuid();
        var r = await new DefinePromotionHandler(_promos, Eligibility, _outbox, _uow).Handle(
            new DefinePromotionCommand(Tenant, id, code, "Hoş geldin", value, currency, _clock.UtcNow.AddDays(10), total, perPlayer, Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : null);
        if (approve)
        {
            Assert.True((await DecidePromo(id, true)).IsSuccess);
        }

        return id;
    }

    private Task<Result> DecidePromo(Guid id, bool approve, AuditContext? audit = null) =>
        new DecidePromotionHandler(_promos, Eligibility, _outbox, _uow).Handle(new DecidePromotionCommand(Tenant, id, approve, audit ?? Audit()), default);

    private Task<Result<IssuedCoupon>> Issue(Guid promo, Guid player, Guid? couponId = null, AuditContext? audit = null) =>
        new IssueCouponHandler(_promos, Eligibility, _policies, new GiverDayTotals(_comps, _promos), new SeqCodes(), _outbox, _uow).Handle(new IssueCouponCommand(Tenant, couponId ?? Guid.NewGuid(), promo, player, audit ?? Audit()), default);

    private Task<Result<RedeemedCoupon>> Redeem(string code, Guid? requestId = null) =>
        new RedeemCouponHandler(_promos, Eligibility, _outbox, _uow).Handle(new RedeemCouponCommand(Tenant, requestId ?? Guid.NewGuid(), code, Audit()), default);

    [Fact]
    public async Task Promotion_define_is_idempotent_and_validated()
    {
        var id = await DefinePromo();
        var handler = new DefinePromotionHandler(_promos, Eligibility, _outbox, _uow);

        var again = await handler.Handle(new DefinePromotionCommand(Tenant, id, "WELCOME", "Hoş geldin", 100m, "TRY", _clock.UtcNow.AddDays(10), 10, 2, Audit()), default);
        var diff = await handler.Handle(new DefinePromotionCommand(Tenant, id, "WELCOME", "Hoş geldin", 200m, "TRY", _clock.UtcNow.AddDays(10), 10, 2, Audit()), default);
        var dupCode = await handler.Handle(new DefinePromotionCommand(Tenant, Guid.NewGuid(), "welcome", "Başka", 10m, "TRY", _clock.UtcNow.AddDays(1), 5, 1, Audit()), default);
        var bad = await handler.Handle(new DefinePromotionCommand(Tenant, Guid.NewGuid(), "X1", "Ad", 0m, "TRY", _clock.UtcNow.AddDays(1), 5, 1, Audit()), default);

        Assert.True(again.IsSuccess);
        Assert.Equal(LoyaltyErrors.DuplicateRequestMismatch, diff.Error);
        Assert.Equal(PromoErrors.CodeTaken, dupCode.Error);
        Assert.True(bad.IsFailure);
        Assert.Single(_promos.Promotions);
    }

    [Fact]
    public async Task Coupon_issue_is_idempotent_stores_value_and_emits_audit()
    {
        var promo = await DefinePromo();
        var player = Guid.NewGuid();
        var cid = Guid.NewGuid();

        var first = await Issue(promo, player, cid);
        var again = await Issue(promo, player, cid);
        var mismatch = await Issue(promo, Guid.NewGuid(), cid);

        Assert.Equal("Issued", first.Value.Status);
        Assert.Equal(first.Value.Code, again.Value.Code);
        Assert.Equal(LoyaltyErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.Single(_promos.Coupons);
        Assert.Equal(1, _promos.Promotions[0].IssuedCount);
        Assert.Single(_outbox.Events.OfType<PromoCouponChangedV1>(), e => e.Change == "Issued");
    }

    [Fact]
    public async Task Limits_restricted_player_inactive_and_expired_are_enforced()
    {
        var promo = await DefinePromo(total: 3, perPlayer: 2);
        var a = Guid.NewGuid();
        await Issue(promo, a);
        await Issue(promo, a);
        var third = await Issue(promo, a);
        await Issue(promo, Guid.NewGuid());
        var total = await Issue(promo, Guid.NewGuid());
        var restricted = Guid.NewGuid();
        _players.Restricted.Add(restricted);
        var blocked = await Issue(promo, restricted);

        Assert.Equal(PromoErrors.PlayerLimitReached, third.Error);
        Assert.Equal(PromoErrors.TotalLimitReached, total.Error);
        Assert.Equal(LoyaltyErrors.PlayerRestricted, blocked.Error);

        _clock.UtcNow = _clock.UtcNow.AddDays(11);
        Assert.Equal(PromoErrors.PromotionInactive, (await Issue(promo, Guid.NewGuid())).Error);
    }

    [Fact]
    public async Task Above_threshold_coupon_needs_a_different_approver_and_cannot_be_used_before()
    {
        var promo = await DefinePromo(value: 20m, currency: "EUR");
        var issuer = Audit();
        var player = Guid.NewGuid();
        var issued = await Issue(promo, player, audit: issuer);
        var decide = new DecideCouponHandler(_promos, Eligibility, _outbox, _uow);

        Assert.Equal("PendingApproval", issued.Value.Status);
        Assert.Equal(PromoErrors.CouponNotUsable, (await Redeem(issued.Value.Code)).Error);
        var self = await decide.Handle(new DecideCouponCommand(Tenant, issued.Value.CouponId, true, issuer), default);
        var ok = await decide.Handle(new DecideCouponCommand(Tenant, issued.Value.CouponId, true, Audit()), default);
        var twice = await decide.Handle(new DecideCouponCommand(Tenant, issued.Value.CouponId, true, Audit()), default);

        Assert.Equal(FourEyesDecision.SameUser, self.Error);
        Assert.True(ok.IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, twice.Error);
        Assert.True((await Redeem(issued.Value.Code)).IsSuccess);
    }

    [Fact]
    public async Task Rejected_coupon_is_voided_and_releases_the_promotion_slot()
    {
        var promo = await DefinePromo(value: 20m, currency: "EUR");
        var issued = await Issue(promo, Guid.NewGuid());

        await new DecideCouponHandler(_promos, Eligibility, _outbox, _uow).Handle(new DecideCouponCommand(Tenant, issued.Value.CouponId, false, Audit()), default);

        Assert.Equal(CouponStatus.Voided, _promos.Coupons[0].Status);
        Assert.Equal(0, _promos.Promotions[0].IssuedCount);
    }

    [Fact]
    public async Task Redeem_is_single_use_idempotent_case_insensitive_and_emits_stored_value()
    {
        var promo = await DefinePromo(value: 100m);
        var issued = await Issue(promo, Guid.NewGuid());
        var req = Guid.NewGuid();
        var code = issued.Value.Code.ToLowerInvariant().Insert(4, "-");

        var first = await Redeem(code, req);
        var again = await Redeem(issued.Value.Code, req);
        var other = await Redeem(issued.Value.Code);

        Assert.True(first.IsSuccess);
        Assert.True(again.IsSuccess);
        Assert.Equal(PromoErrors.CouponAlreadyRedeemed, other.Error);
        var ev = Assert.Single(_outbox.Events.OfType<FreePlayRedeemedV1>());
        Assert.Equal(100m, ev.Amount);
        Assert.Equal(100m, ev.TryAmount);
        Assert.NotEqual(Guid.Empty, ev.Audit.CorrelationId);
    }

    [Fact]
    public async Task Restricted_player_cannot_redeem_unknown_code_is_not_found_and_void_only_unused()
    {
        var promo = await DefinePromo();
        var player = Guid.NewGuid();
        var issued = await Issue(promo, player);
        var other = await Issue(promo, Guid.NewGuid());
        _players.Restricted.Add(player);

        Assert.Equal(LoyaltyErrors.PlayerRestricted, (await Redeem(issued.Value.Code)).Error);
        Assert.Equal(PromoErrors.CouponNotFound, (await Redeem("ZZZZZZZZZZZZ")).Error);
        var voider = new VoidCouponHandler(_promos, Eligibility, _outbox, _uow);
        Assert.True((await voider.Handle(new VoidCouponCommand(Tenant, other.Value.CouponId, Audit()), default)).IsSuccess);
        Assert.Equal(PromoErrors.CouponNotUsable, (await Redeem(other.Value.Code)).Error);
        Assert.Equal(PromoErrors.CouponNotVoidable, (await voider.Handle(new VoidCouponCommand(Tenant, other.Value.CouponId, Audit()), default)).Error);
    }

    [Fact]
    public async Task Promotion_definition_needs_a_different_approver_and_unapproved_promotion_issues_nothing()
    {
        var definer = Audit();
        var id = Guid.NewGuid();
        await new DefinePromotionHandler(_promos, Eligibility, _outbox, _uow).Handle(
            new DefinePromotionCommand(Tenant, id, "NEW", "Yeni", 100m, "TRY", _clock.UtcNow.AddDays(10), 10, 2, definer), default);

        Assert.Equal(PromoErrors.PromotionNotApproved, (await Issue(id, Guid.NewGuid())).Error);
        Assert.Equal(FourEyesDecision.SameUser, (await DecidePromo(id, true, definer)).Error);
        Assert.Equal(PromoErrors.PromotionNotApproved, (await new SetPromotionActiveHandler(_promos, Eligibility, _outbox, _uow)
            .Handle(new SetPromotionActiveCommand(Tenant, id, true, Audit()), default)).Error);

        Assert.True((await DecidePromo(id, true)).IsSuccess);
        Assert.True((await Issue(id, Guid.NewGuid())).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await DecidePromo(id, false)).Error);
    }

    [Fact]
    public async Task Rejected_promotion_stays_inactive_and_cannot_be_reactivated()
    {
        var id = await DefinePromo(approve: false);
        Assert.True((await DecidePromo(id, false)).IsSuccess);

        Assert.Equal(PromoErrors.PromotionInactive, (await Issue(id, Guid.NewGuid())).Error);
        Assert.Equal(PromoErrors.PromotionInactive, (await new SetPromotionActiveHandler(_promos, Eligibility, _outbox, _uow)
            .Handle(new SetPromotionActiveCommand(Tenant, id, true, Audit()), default)).Error);
    }

    [Fact]
    public async Task Approval_threshold_comes_from_facility_policy()
    {
        var promo = await DefinePromo(value: 300m, perPlayer: 5);
        _policies.Policy = CompPolicy.Create(5_000m, 250m, 10_000m).Value;

        var issued = await Issue(promo, Guid.NewGuid());

        Assert.Equal("PendingApproval", issued.Value.Status);
    }

    [Fact]
    public async Task Splitting_into_small_coupons_cannot_bypass_four_eyes_for_the_same_player()
    {
        var promo = await DefinePromo(value: 200m, perPlayer: 5);
        var player = Guid.NewGuid();

        var first = await Issue(promo, player);
        var second = await Issue(promo, player);
        var third = await Issue(promo, player);

        Assert.Equal("Issued", first.Value.Status);
        Assert.Equal("Issued", second.Value.Status);
        Assert.Equal("PendingApproval", third.Value.Status);
    }

    [Fact]
    public async Task Issuer_daily_total_is_capped_by_policy()
    {
        _policies.Policy = CompPolicy.Create(1_000m, 500m, 1_000m).Value;
        var promo = await DefinePromo(value: 400m, total: 10, perPlayer: 5);
        var host = Audit();

        Assert.True((await Issue(promo, Guid.NewGuid(), audit: host)).IsSuccess);
        Assert.True((await Issue(promo, Guid.NewGuid(), audit: host)).IsSuccess);
        Assert.Equal(LoyaltyErrors.CompDailyLimitExceeded, (await Issue(promo, Guid.NewGuid(), audit: host)).Error);
        Assert.True((await Issue(promo, Guid.NewGuid(), audit: Audit())).IsSuccess);
    }

    [Fact]
    public async Task Issuer_daily_total_is_one_combined_figure_with_direct_comps_and_coupons()
    {
        var promo = await DefinePromo(value: 400m, total: 10, perPlayer: 5);
        var host = Audit();
        _comps.Given[host.Actor] = 9_300m; // doğrudan comp'lar
        var context = new CompContextReader(_policies, new GiverDayTotals(_comps, _promos), _clock);

        Assert.True((await Issue(promo, Guid.NewGuid(), audit: host)).IsSuccess); // 9.700
        Assert.Equal(LoyaltyErrors.CompDailyLimitExceeded, (await Issue(promo, Guid.NewGuid(), audit: host)).Error); // 10.100 > 10.000

        var ctx = await context.For(Tenant, host.Actor, default);
        Assert.Equal(9_700m, ctx.GivenTodayTry); // comp tarafı kuponu da görür
    }

    [Fact]
    public async Task Coupon_above_the_per_item_ceiling_is_rejected()
    {
        _policies.Policy = CompPolicy.Create(300m, 200m, 10_000m).Value;
        var promo = await DefinePromo(value: 400m);

        Assert.Equal(LoyaltyErrors.CompAboveCeiling, (await Issue(promo, Guid.NewGuid())).Error);
    }

    [Fact]
    public async Task Deactivated_promotion_blocks_redeem_but_repeat_of_a_done_redeem_still_succeeds()
    {
        var promo = await DefinePromo();
        var issued = await Issue(promo, Guid.NewGuid());
        var other = await Issue(promo, Guid.NewGuid());
        var req = Guid.NewGuid();
        Assert.True((await Redeem(issued.Value.Code, req)).IsSuccess);

        await new SetPromotionActiveHandler(_promos, Eligibility, _outbox, _uow).Handle(new SetPromotionActiveCommand(Tenant, promo, false, Audit()), default);

        Assert.Equal(PromoErrors.PromotionInactive, (await Redeem(other.Value.Code)).Error);
        Assert.True((await Redeem(issued.Value.Code, req)).IsSuccess);
    }

    [Fact]
    public async Task Approval_lists_show_who_requested_with_the_display_name()
    {
        var requester = UserId.New();
        var promo = Guid.NewGuid();
        await new DefinePromotionHandler(_promos, Eligibility, _outbox, _uow).Handle(
            new DefinePromotionCommand(Tenant, promo, "REQ", "Talep", 100m, "TRY", _clock.UtcNow.AddDays(10), 10, 2, Audit(requester)), default);
        var names = new FakeUserNames(requester, "Host Ayşe");

        var promoRow = Assert.Single(await new ListPromotionsHandler(_promos, names).Handle(new ListPromotionsQuery(Tenant), default));
        Assert.Equal((requester.Value, "Host Ayşe", "Pending"), (promoRow.RequestedBy, promoRow.RequestedByName, promoRow.Approval));

        var (tid, _) = await RunningTournament(100m, 3, 50m, 30m, 20m);
        var tournamentsBefore = (await new ListTournamentsHandler(_tournaments, names).Handle(new ListTournamentsQuery(Tenant, null), default)).Single(t => t.Id == tid);
        Assert.Null(tournamentsBefore.FinishRequestedBy);
        await new RequestFinishHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new RequestFinishCommand(Tenant, tid, Audit(requester)), default);
        var after = (await new ListTournamentsHandler(_tournaments, names).Handle(new ListTournamentsQuery(Tenant, null), default)).Single(t => t.Id == tid);
        Assert.Equal((requester.Value, "Host Ayşe"), (after.FinishRequestedBy, after.FinishRequestedByName));
    }

    [Fact]
    public async Task Tournament_finish_approval_rechecks_winner_eligibility()
    {
        var (tid, _) = await RunningTournament(100m, 3, 50m, 30m, 20m);
        await new SetScoreHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(1), 10m, Audit()), default);
        await new RequestFinishHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new RequestFinishCommand(Tenant, tid, Audit()), default);
        var decide = new DecideFinishHandler(_tournaments, Eligibility, _outbox, _uow);
        _players.Restricted.Add(_playerIds.GetOrAdd(1));

        Assert.Equal(LoyaltyErrors.PlayerRestricted, (await decide.Handle(new DecideFinishCommand(Tenant, tid, true, Audit()), default)).Error);
        Assert.Empty(_outbox.Events.OfType<TournamentPrizeAwardedV1>());
        Assert.Equal(TournamentStatus.FinishPending, _tournaments.Items[0].Status);

        Assert.True((await decide.Handle(new DecideFinishCommand(Tenant, tid, false, Audit()), default)).IsSuccess);
        Assert.Equal(TournamentStatus.Running, _tournaments.Items[0].Status);
    }

    [Fact]
    public async Task Other_tenant_cannot_use_a_coupon()
    {
        var promo = await DefinePromo();
        var issued = await Issue(promo, Guid.NewGuid());

        var result = await new RedeemCouponHandler(_promos, Eligibility, _outbox, _uow).Handle(
            new RedeemCouponCommand(new TenantId(Guid.NewGuid()), Guid.NewGuid(), issued.Value.Code, Audit()), default);

        Assert.Equal(PromoErrors.CouponNotFound, result.Error);
    }

    [Fact]
    public void Coupon_codes_from_the_real_alphabet_are_normalized_to_12_chars()
    {
        Assert.Equal("ABCDEFGHJKMN", Coupon.NormalizeCode("abcd-efgh-jkmn"));
        Assert.Null(Coupon.NormalizeCode("short"));
    }

    private async Task<(Guid Tournament, AuditContext Starter)> RunningTournament(decimal fee = 100m, int players = 3, params decimal[] percents)
    {
        var id = Guid.NewGuid();
        var pct = percents.Length == 0 ? new[] { 50m, 30m, 20m } : percents;
        var def = await new DefineTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(
            new DefineTournamentCommand(Tenant, id, "Pazar", fee, "TRY", 10, pct, Audit()), default);
        Assert.True(def.IsSuccess);
        for (var i = 0; i < players; i++)
        {
            var reg = await new RegisterTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(
                new RegisterTournamentCommand(Tenant, id, Guid.NewGuid(), _playerIds.GetOrAdd(i), Audit()), default);
            Assert.True(reg.IsSuccess);
            _clock.UtcNow = _clock.UtcNow.AddSeconds(1); // kayıt sırası belirleyici olsun
        }

        var starter = Audit();
        Assert.True((await new StartTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new StartTournamentCommand(Tenant, id, starter), default)).IsSuccess);
        return (id, starter);
    }

    private readonly PlayerIds _playerIds = new();

    [Fact]
    public async Task Registration_is_idempotent_limited_and_collects_fee_once()
    {
        var id = Guid.NewGuid();
        await new DefineTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new DefineTournamentCommand(Tenant, id, "T", 50m, "TRY", 2, [100m], Audit()), default);
        var reg = new RegisterTournamentHandler(_tournaments, Eligibility, _outbox, _uow);
        var p1 = Guid.NewGuid();
        var r1 = Guid.NewGuid();

        await reg.Handle(new RegisterTournamentCommand(Tenant, id, r1, p1, Audit()), default);
        var again = await reg.Handle(new RegisterTournamentCommand(Tenant, id, r1, p1, Audit()), default);
        var dupPlayer = await reg.Handle(new RegisterTournamentCommand(Tenant, id, Guid.NewGuid(), p1, Audit()), default);
        var mismatch = await reg.Handle(new RegisterTournamentCommand(Tenant, id, r1, Guid.NewGuid(), Audit()), default);
        await reg.Handle(new RegisterTournamentCommand(Tenant, id, Guid.NewGuid(), Guid.NewGuid(), Audit()), default);
        var full = await reg.Handle(new RegisterTournamentCommand(Tenant, id, Guid.NewGuid(), Guid.NewGuid(), Audit()), default);

        Assert.True(again.IsSuccess);
        Assert.Equal(TournamentErrors.AlreadyRegistered, dupPlayer.Error);
        Assert.Equal(LoyaltyErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.Equal(TournamentErrors.Full, full.Error);
        Assert.Equal(2, _outbox.Events.OfType<TournamentEntryFeeCollectedV1>().Count());
        Assert.All(_outbox.Events.OfType<TournamentEntryFeeCollectedV1>(), e => Assert.Equal(50m, e.Amount));
    }

    [Fact]
    public async Task Restricted_player_cannot_register_and_withdraw_refunds_only_before_start()
    {
        var id = Guid.NewGuid();
        await new DefineTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new DefineTournamentCommand(Tenant, id, "T", 50m, "TRY", 5, [100m], Audit()), default);
        var reg = new RegisterTournamentHandler(_tournaments, Eligibility, _outbox, _uow);
        var bad = Guid.NewGuid();
        _players.Restricted.Add(bad);
        var p = Guid.NewGuid();
        await reg.Handle(new RegisterTournamentCommand(Tenant, id, Guid.NewGuid(), p, Audit()), default);
        var wd = new WithdrawTournamentHandler(_tournaments, Eligibility, _outbox, _uow);

        Assert.Equal(LoyaltyErrors.PlayerRestricted, (await reg.Handle(new RegisterTournamentCommand(Tenant, id, Guid.NewGuid(), bad, Audit()), default)).Error);
        Assert.True((await wd.Handle(new WithdrawTournamentCommand(Tenant, id, p, Audit()), default)).IsSuccess);
        Assert.Equal(TournamentErrors.NotRegistered, (await wd.Handle(new WithdrawTournamentCommand(Tenant, id, p, Audit()), default)).Error);
        Assert.Single(_outbox.Events.OfType<TournamentEntryFeeRefundedV1>());
    }

    [Fact]
    public async Task Start_needs_two_players_and_standings_order_by_score_then_registration()
    {
        var id = Guid.NewGuid();
        await new DefineTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new DefineTournamentCommand(Tenant, id, "T", 0m, "TRY", 5, [100m], Audit()), default);
        Assert.Equal(TournamentErrors.TooFewPlayers, (await new StartTournamentHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new StartTournamentCommand(Tenant, id, Audit()), default)).Error);

        var (tid, _) = await RunningTournament(0m, 3);
        var score = new SetScoreHandler(_tournaments, Eligibility, _outbox, _uow);
        await score.Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(2), 90m, Audit()), default);
        await score.Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(0), 50m, Audit()), default);
        await score.Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(1), 50m, Audit()), default);

        var standings = (await new StandingsHandler(_tournaments, new FakePlayerNames()).Handle(new StandingsQuery(Tenant, tid), default)).Value;

        Assert.Equal([_playerIds.GetOrAdd(2), _playerIds.GetOrAdd(0), _playerIds.GetOrAdd(1)], standings.Select(s => s.PlayerId).ToArray());
        Assert.All(standings, s => Assert.Equal(($"P-{s.PlayerId:N}"[..10], "Ad S."), (s.PlayerNumber, s.PlayerName)));
        Assert.DoesNotContain(_outbox.Events.OfType<TournamentEntryFeeCollectedV1>(), e => e.Amount == 0);
        Assert.Equal(TournamentErrors.InvalidScore, (await score.Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(0), -1m, Audit()), default)).Error);
    }

    [Fact]
    public async Task Finish_requires_a_different_approver_pays_pool_share_and_second_decision_fails()
    {
        var (tid, _) = await RunningTournament(100m, 3, 50m, 30m, 20m);
        var score = new SetScoreHandler(_tournaments, Eligibility, _outbox, _uow);
        await score.Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(1), 10m, Audit()), default);
        var requester = Audit();
        var req = new RequestFinishHandler(_tournaments, Eligibility, _outbox, _uow);
        var decide = new DecideFinishHandler(_tournaments, Eligibility, _outbox, _uow);
        await req.Handle(new RequestFinishCommand(Tenant, tid, requester), default);

        var self = await decide.Handle(new DecideFinishCommand(Tenant, tid, true, requester), default);
        var frozen = await score.Handle(new SetScoreCommand(Tenant, tid, _playerIds.GetOrAdd(0), 99m, Audit()), default);
        var ok = await decide.Handle(new DecideFinishCommand(Tenant, tid, true, Audit()), default);
        var twice = await decide.Handle(new DecideFinishCommand(Tenant, tid, true, Audit()), default);

        Assert.Equal(FourEyesDecision.SameUser, self.Error);
        Assert.Equal(TournamentErrors.WrongState, frozen.Error);
        Assert.True(ok.IsSuccess);
        Assert.Equal(TournamentErrors.WrongState, twice.Error);
        var prizes = _outbox.Events.OfType<TournamentPrizeAwardedV1>().OrderBy(p => p.Place).ToList();
        Assert.Equal([150m, 90m, 60m], prizes.Select(p => p.Amount).ToArray());
        Assert.True(prizes.Sum(p => p.Amount) <= 300m);
        Assert.Equal(_playerIds.GetOrAdd(1), prizes[0].PlayerId);
    }

    [Fact]
    public async Task Rejected_finish_returns_to_running_and_prize_rounding_never_exceeds_pool()
    {
        var (tid, _) = await RunningTournament(33.33m, 3, 33.33m, 33.33m, 33.34m);
        var requester = Audit();
        await new RequestFinishHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new RequestFinishCommand(Tenant, tid, requester), default);
        var decide = new DecideFinishHandler(_tournaments, Eligibility, _outbox, _uow);

        await decide.Handle(new DecideFinishCommand(Tenant, tid, false, Audit()), default);
        Assert.Equal(TournamentStatus.Running, _tournaments.Items[0].Status);

        await new RequestFinishHandler(_tournaments, Eligibility, _outbox, _uow).Handle(new RequestFinishCommand(Tenant, tid, requester), default);
        await decide.Handle(new DecideFinishCommand(Tenant, tid, true, Audit()), default);

        var pool = 33.33m * 3;
        Assert.True(_outbox.Events.OfType<TournamentPrizeAwardedV1>().Sum(p => p.Amount) <= pool);
    }

    [Fact]
    public void Prize_percentages_over_100_are_rejected()
    {
        Assert.True(Tournament.Define(Guid.NewGuid(), Tenant, "T", 10m, "TRY", 5, [60m, 50m], DateTimeOffset.UtcNow).IsFailure);
        Assert.True(Tournament.Define(Guid.NewGuid(), Tenant, "T", 10m, "TRY", 1, [100m], DateTimeOffset.UtcNow).IsFailure);
        Assert.True(Tournament.Define(Guid.NewGuid(), Tenant, new string('a', 101), 10m, "TRY", 5, [100m], DateTimeOffset.UtcNow).IsFailure);
    }

    private sealed class PlayerIds
    {
        private readonly List<Guid> _ids = [];

        public Guid GetOrAdd(int index)
        {
            while (_ids.Count <= index)
            {
                _ids.Add(Guid.NewGuid());
            }

            return _ids[index];
        }
    }
}
