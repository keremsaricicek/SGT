using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Loyalty.Application.DirectComps;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Tests;

public sealed class DirectCompTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly Guid Player = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeComps _comps = new();
    private readonly FakePolicies _policies = new();
    private readonly FakePlayers _players = new();
    private readonly FakeRates _rates = new();
    private readonly CountingUnitOfWork _unitOfWork = new();
    private readonly FixedClock _clock = new();

    private static AuditContext Audit(UserId? actor = null) => new(actor ?? UserId.New(), "HOST-1", ReasonCode.Of("COMP"), Guid.NewGuid());

    private GiveDirectCompHandler Give() => new(_comps, _players, Context(), Rates(), _unitOfWork);

    private DecideDirectCompHandler Decide() => new(_comps, _players, Context(), Rates(), _unitOfWork);

    private CompContextReader Context() => new(_policies, new GiverDayTotals(_comps, new FakePromos()), _clock);

    private CompRateProvider Rates() => new(_rates, _clock);

    private Task<Result<Guid>> GiveAs(UserId actor, decimal amount, string kind = "Food", string currency = "TRY", Guid? id = null) =>
        Give().Handle(new GiveDirectCompCommand(Tenant, id ?? Guid.NewGuid(), Player, kind, currency, amount, "Akşam yemeği", Audit(actor)), default);

    [Fact]
    public async Task KK1_below_threshold_is_granted_immediately_above_threshold_waits_for_second_person()
    {
        var host = UserId.New();
        var small = await GiveAs(host, 1_000m);
        var big = await GiveAs(host, 1_000.01m);

        Assert.Equal(DirectCompStatus.Granted, _comps.Items[small.Value].Status);
        Assert.Equal(DirectCompStatus.Pending, _comps.Items[big.Value].Status);
        Assert.False(_comps.Items[big.Value].IsEffective);
    }

    [Fact]
    public async Task KK2_over_ceiling_and_over_daily_total_are_refused()
    {
        var host = UserId.New();

        var tooBig = await GiveAs(host, 5_000.01m);
        Assert.Equal(LoyaltyErrors.CompAboveCeiling, tooBig.Error);

        Assert.True((await GiveAs(host, 1_000m)).IsSuccess);
        _comps.GivenToday[host] = 8_500m;
        var daily = await GiveAs(host, 600m);
        Assert.Equal(LoyaltyErrors.CompDailyLimitExceeded, daily.Error);
        Assert.True((await GiveAs(host, 500m)).IsSuccess);
    }

    [Fact]
    public async Task Pending_comps_count_toward_daily_total_and_approval_does_not_count_itself_twice()
    {
        var host = UserId.New();
        var a = await GiveAs(host, 3_000m); // Pending
        var b = await GiveAs(host, 3_000m); // Pending
        var c = await GiveAs(host, 3_000m); // Pending
        var d = await GiveAs(host, 3_000m); // 12.000 > 10.000

        Assert.Equal(LoyaltyErrors.CompDailyLimitExceeded, d.Error);
        Assert.True((await Decide().Handle(new DecideDirectCompCommand(Tenant, a.Value, true, Audit()), default)).IsSuccess);
        Assert.True((await Decide().Handle(new DecideDirectCompCommand(Tenant, b.Value, true, Audit()), default)).IsSuccess);
        Assert.True((await Decide().Handle(new DecideDirectCompCommand(Tenant, c.Value, true, Audit()), default)).IsSuccess);
        Assert.True((await GiveAs(host, 1_000m)).IsSuccess); // 9.000 + 1.000 = tam limit
        Assert.Equal(LoyaltyErrors.CompDailyLimitExceeded, (await GiveAs(host, 0.01m)).Error);
    }

    [Fact]
    public async Task Approval_counts_the_day_the_comp_was_requested_not_today()
    {
        var comp = (await GiveAs(UserId.New(), 3_000m)).Value;
        _comps.DaysQueried.Clear();
        var old = DirectComp.Restore(Guid.NewGuid(), Tenant, Player, CompKind.Room, Money.Of(3_000m, "TRY"), 1m, 3_000m, "Oda",
            Now.AddDays(-5), UserId.New(), DirectCompStatus.Pending, FourEyesDecision.Request(UserId.New()));
        _comps.Add(old);

        await Decide().Handle(new DecideDirectCompCommand(Tenant, old.Id, true, Audit()), default);

        Assert.Equal(BusinessDay.For(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now.AddDays(-5), BusinessCalendar.TimeZone).DateTime)), _comps.DaysQueried.Single());
        Assert.NotEqual(Guid.Empty, comp);
    }

    [Fact]
    public async Task KK3_second_person_decides_and_giver_cannot_and_only_once()
    {
        var host = UserId.New();
        var id = (await GiveAs(host, 3_000m)).Value;

        var self = await Decide().Handle(new DecideDirectCompCommand(Tenant, id, true, Audit(host)), default);
        var ok = await Decide().Handle(new DecideDirectCompCommand(Tenant, id, true, Audit()), default);
        var again = await Decide().Handle(new DecideDirectCompCommand(Tenant, id, false, Audit()), default);

        Assert.Equal(LoyaltyErrors.FourEyesRequired, self.Error);
        Assert.True(ok.IsSuccess);
        Assert.Equal(DirectCompStatus.Approved, _comps.Items[id].Status);
        Assert.Equal(LoyaltyErrors.AlreadyDecided, again.Error);
    }

    [Fact]
    public async Task KK3_approval_rereads_rate_ceiling_and_stores_approval_time_values()
    {
        _rates.Sell = 40m;
        var host = UserId.New();
        var id = (await GiveAs(host, 50m, currency: "EUR")).Value; // 2.000 TRY, Pending
        Assert.Equal(2_000m, _comps.Items[id].TryAmount);

        _rates.Sell = 120m; // 6.000 TRY > tavan
        var over = await Decide().Handle(new DecideDirectCompCommand(Tenant, id, true, Audit()), default);
        Assert.Equal(LoyaltyErrors.CompAboveCeiling, over.Error);
        Assert.Equal(DirectCompStatus.Pending, _comps.Items[id].Status);

        _rates.Sell = 50m;
        Assert.True((await Decide().Handle(new DecideDirectCompCommand(Tenant, id, true, Audit()), default)).IsSuccess);
        Assert.Equal(2_500m, _comps.Items[id].TryAmount);
        Assert.Equal(50m, _comps.Items[id].TryRate);
    }

    [Fact]
    public async Task KK3_reject_is_always_possible_and_makes_comp_ineffective()
    {
        var id = (await GiveAs(UserId.New(), 3_000m)).Value;
        _players.Restricted = true;

        var result = await Decide().Handle(new DecideDirectCompCommand(Tenant, id, false, Audit()), default);

        Assert.True(result.IsSuccess);
        Assert.Equal(DirectCompStatus.Rejected, _comps.Items[id].Status);
        Assert.False(_comps.Items[id].IsEffective);
    }

    [Fact]
    public async Task KK4_restricted_player_gets_no_comp_on_give_or_on_approval()
    {
        var id = (await GiveAs(UserId.New(), 3_000m)).Value;
        _players.Restricted = true;

        var give = await GiveAs(UserId.New(), 10m);
        var approve = await Decide().Handle(new DecideDirectCompCommand(Tenant, id, true, Audit()), default);

        Assert.Equal(LoyaltyErrors.PlayerRestricted, give.Error);
        Assert.Equal(LoyaltyErrors.PlayerRestricted, approve.Error);
        Assert.Equal(DirectCompStatus.Pending, _comps.Items[id].Status);
    }

    [Fact]
    public async Task KK4_unknown_player_and_missing_rate_and_bad_input_are_refused()
    {
        _players.Missing = true;
        Assert.Equal(LoyaltyErrors.PlayerNotFound, (await GiveAs(UserId.New(), 10m)).Error);
        _players.Missing = false;
        _rates.Sell = null;
        Assert.Equal(LoyaltyErrors.RateMissing, (await GiveAs(UserId.New(), 10m, currency: "USD")).Error);
        Assert.Equal(LoyaltyErrors.UnsupportedCurrency, (await GiveAs(UserId.New(), 10m, currency: "JPY")).Error);
        Assert.Equal(LoyaltyErrors.InvalidCompKind, (await GiveAs(UserId.New(), 10m, kind: "Gold")).Error);
        Assert.Equal(LoyaltyErrors.InvalidCompAmount, (await GiveAs(UserId.New(), 0m)).Error);
        Assert.Equal(LoyaltyErrors.InvalidCompAmount, (await GiveAs(UserId.New(), 1.234m)).Error);
        var noText = await Give().Handle(new GiveDirectCompCommand(Tenant, Guid.NewGuid(), Player, "Food", "TRY", 10m, " ", Audit()), default);
        Assert.Equal(LoyaltyErrors.DescriptionRequired, noText.Error);
    }

    [Fact]
    public async Task KK5_cash_kinds_emit_finance_event_only_when_effective_and_not_when_rejected()
    {
        var host = UserId.New();
        var cashback = await GiveAs(host, 500m, "Cashback");
        var food = await GiveAs(host, 500m, "Food");
        var pendingCash = await GiveAs(host, 3_000m, "Cash");
        var rejected = await GiveAs(host, 3_000m, "Cash");

        Assert.True(_comps.Items[cashback.Value].IsCash);
        Assert.False(_comps.Items[food.Value].IsCash);
        Assert.True(_comps.Items[cashback.Value].IsEffective);
        Assert.False(_comps.Items[pendingCash.Value].IsEffective); // Finance olayı yalnız etkin olunca üretilir

        await Decide().Handle(new DecideDirectCompCommand(Tenant, pendingCash.Value, true, Audit()), default);
        await Decide().Handle(new DecideDirectCompCommand(Tenant, rejected.Value, false, Audit()), default);

        Assert.True(_comps.Items[pendingCash.Value].IsEffective && _comps.Items[pendingCash.Value].IsCash);
        Assert.False(_comps.Items[rejected.Value].IsEffective);
    }

    [Fact]
    public async Task KK6_same_comp_id_returns_stored_result_and_different_content_is_mismatch()
    {
        var host = UserId.New();
        var id = Guid.NewGuid();

        var first = await GiveAs(host, 100m, id: id);
        _rates.Sell = 99m;
        var again = await GiveAs(host, 100m, id: id);
        var other = await GiveAs(host, 101m, id: id);

        Assert.Equal(first.Value, again.Value);
        Assert.Equal(LoyaltyErrors.DuplicateRequestMismatch, other.Error);
        Assert.Single(_comps.Items);
    }

    [Fact]
    public async Task KK7_changes_carry_audit_and_decision_adds_second_change()
    {
        var comp = DirectComp.Create(Guid.NewGuid(), Tenant, Player, CompKind.Room, Money.Of(3_000m, "TRY"), 1m, "Oda", CompPolicy.Default, 0m, Audit(), Now).Value;
        var approver = Audit();
        comp.Decide(true, 1m, CompPolicy.Default, 0m, approver, Now);

        Assert.Equal([DirectCompChangeKind.PendingApproval, DirectCompChangeKind.Approved], comp.PendingChanges.Select(c => c.Kind));
        Assert.Equal(approver, comp.PendingChanges[1].Audit);
        await Task.CompletedTask;
    }

    [Fact]
    public void Money_rounding_is_explicit_away_from_zero()
    {
        Assert.Equal(0.02m, DirectComp.ToTry(0.01m, 1.5m)); // 0,015 -> 0,02
        Assert.Equal(1_234.57m, DirectComp.ToTry(10m, 123.4567m));
    }

    [Fact]
    public async Task KK9_policy_change_is_four_eyes_validated_and_applies_on_approval()
    {
        var proposer = UserId.New();
        var propose = new ProposeCompPolicyHandler(_policies, _unitOfWork, _clock);
        var decide = new DecideCompPolicyHandler(_policies, _unitOfWork, _clock);
        var id = Guid.NewGuid();

        var bad = await propose.Handle(new ProposeCompPolicyCommand(Tenant, Guid.NewGuid(), 100m, 200m, 300m, Audit(proposer)), default);
        var ok = await propose.Handle(new ProposeCompPolicyCommand(Tenant, id, 8_000m, 500m, 20_000m, Audit(proposer)), default);
        var again = await propose.Handle(new ProposeCompPolicyCommand(Tenant, id, 8_000m, 500m, 20_000m, Audit(proposer)), default);
        var mismatch = await propose.Handle(new ProposeCompPolicyCommand(Tenant, id, 9_000m, 500m, 20_000m, Audit(proposer)), default);
        Assert.Equal(LoyaltyErrors.InvalidCompPolicy, bad.Error);
        Assert.Equal(ok.Value, again.Value);
        Assert.Equal(LoyaltyErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.Equal(CompPolicy.DefaultMaxPerComp, _policies.Policy.MaxPerComp); // henüz geçerli değil

        var self = await decide.Handle(new DecideCompPolicyCommand(Tenant, id, true, Audit(proposer)), default);
        var approved = await decide.Handle(new DecideCompPolicyCommand(Tenant, id, true, Audit()), default);
        var twice = await decide.Handle(new DecideCompPolicyCommand(Tenant, id, true, Audit()), default);

        Assert.Equal(LoyaltyErrors.FourEyesRequired, self.Error);
        Assert.True(approved.IsSuccess);
        Assert.Equal(LoyaltyErrors.AlreadyDecided, twice.Error);
        Assert.Equal(8_000m, _policies.Policy.MaxPerComp);
        Assert.Equal(500m, _policies.Policy.ApprovalThreshold);
    }

    [Fact]
    public async Task KK9_rejected_policy_proposal_leaves_policy_unchanged()
    {
        var id = (await new ProposeCompPolicyHandler(_policies, _unitOfWork, _clock)
            .Handle(new ProposeCompPolicyCommand(Tenant, Guid.NewGuid(), 8_000m, 500m, 20_000m, Audit()), default)).Value;

        await new DecideCompPolicyHandler(_policies, _unitOfWork, _clock).Handle(new DecideCompPolicyCommand(Tenant, id, false, Audit()), default);

        Assert.Equal(CompPolicy.Default, _policies.Policy);
    }

    [Fact]
    public async Task KK10_list_pages_with_cursor_and_filters_before_taking()
    {
        var host = UserId.New();
        for (var i = 0; i < 5; i++)
        {
            await GiveAs(host, 10m + i);
        }

        var handler = new ListDirectCompsHandler(_comps);
        var page1 = await handler.Handle(new ListDirectCompsQuery(Tenant, null, null, null, null, 2), default);

        Assert.Equal(2, page1.Items.Count);
        Assert.NotNull(page1.NextBeforeId);
        Assert.Empty((await handler.Handle(new ListDirectCompsQuery(Tenant, null, "Pending", null, null, 10), default)).Items);
    }

    private sealed class FakeComps : IDirectCompRepository, IDirectCompReader
    {
        public Dictionary<Guid, DirectComp> Items { get; } = [];

        public Dictionary<UserId, decimal> GivenToday { get; } = [];

        public Task<DirectComp?> Get(TenantId tenantId, Guid compId, CancellationToken ct) =>
            Task.FromResult(Items.GetValueOrDefault(compId));

        public void Add(DirectComp comp) => Items[comp.Id] = comp;

        public List<BusinessDay> DaysQueried { get; } = [];

        public Task<decimal> CommittedTotalTry(TenantId tenantId, UserId giver, BusinessDay day, Guid? excludeCompId, CancellationToken ct)
        {
            DaysQueried.Add(day);
            return Task.FromResult(GivenToday.GetValueOrDefault(giver) + Items.Values
                .Where(c => c.RequestedBy == giver && c.Id != excludeCompId && c.Status != DirectCompStatus.Rejected).Sum(c => c.TryAmount));
        }

        public Task LockGiverDay(TenantId tenantId, UserId giver, BusinessDay day, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<DirectComp>> List(TenantId tenantId, DirectCompPageRequest page, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<DirectComp>>(Items.Values
                .Where(c => page.Status is null || c.Status == page.Status)
                .OrderByDescending(c => c.RequestedAt).ThenByDescending(c => c.Id).Take(page.Take + 1).ToList());
    }

    private sealed class FakePolicies : ICompPolicyStore
    {
        private readonly Dictionary<Guid, CompPolicyProposal> _proposals = [];

        public CompPolicy Policy { get; private set; } = CompPolicy.Default;

        public Task<CompPolicy> Current(TenantId tenantId, CancellationToken ct) => Task.FromResult(Policy);

        public Task<CompPolicyProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct) =>
            Task.FromResult(_proposals.GetValueOrDefault(proposalId));

        public void Add(CompPolicyProposal proposal) => _proposals[proposal.Id] = proposal;

        public void Apply(TenantId tenantId, CompPolicy policy) => Policy = policy;
    }

    private sealed class FakePlayers : IPlayerStatusQuery
    {
        public bool Restricted { get; set; }

        public bool Missing { get; set; }

        public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult<PlayerStatusDto?>(Missing ? null : new PlayerStatusDto(playerId, "P000001", Restricted));
    }

    private sealed class FakeRates : IExchangeRateQuery
    {
        public decimal? Sell { get; set; } = 40m;

        public Task<ExchangeRateDto?> RateAt(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct) =>
            Task.FromResult<ExchangeRateDto?>(Sell is { } s ? new ExchangeRateDto(currency, s - 1, s, at) : null);
    }

    private sealed class CountingUnitOfWork : ILoyaltyUnitOfWork
    {
        public Task Commit(CancellationToken ct) => Task.CompletedTask;

        public void Release()
        {
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
