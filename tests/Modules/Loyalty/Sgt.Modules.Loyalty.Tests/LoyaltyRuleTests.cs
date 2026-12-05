using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Loyalty.Application.Comps;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Tests;

public sealed class LoyaltyRuleTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly Guid Player = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeRuleStore _store = new();
    private readonly FakeAccounts _accounts = new();
    private readonly FakeCandidates _candidates;
    private readonly FakeUow _uow;
    private readonly FixedClock _clock = new();

    public LoyaltyRuleTests()
    {
        _candidates = new FakeCandidates(_accounts);
        _uow = new FakeUow(_accounts);
    }

    private static AuditContext Audit(UserId? actor = null) => new(actor ?? UserId.New(), "PC-1", ReasonCode.Of("RULES"), Guid.NewGuid());

    private ProposeLoyaltyRulesHandler Propose() => new(_store, _uow, _clock);

    private DecideLoyaltyRulesHandler Decide() => new(_store, _uow, _clock);

    private ExpirePointsHandler Expire() => new(_store, _candidates, _accounts, _uow, _clock);

    private static ProposeLoyaltyRulesCommand Cmd(Guid id, AuditContext audit, decimal rate = 50m, long min = 10, long max = 5_000, long s = 500, long g = 2_000, long p = 10_000, int months = 12) =>
        new(Tenant, id, rate, min, max, s, g, p, months, audit);

    private async Task Activate(int months = 12)
    {
        var id = Guid.NewGuid();
        await Propose().Handle(Cmd(id, Audit(), months: months), default);
        await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, id, true, Audit()), default);
    }

    [Fact]
    public async Task KK1_KK2_proposal_needs_second_person_and_approval_creates_new_version()
    {
        var proposer = UserId.New();
        var id = Guid.NewGuid();

        var created = await Propose().Handle(Cmd(id, Audit(proposer)), default);
        var again = await Propose().Handle(Cmd(id, Audit(proposer)), default);
        var mismatch = await Propose().Handle(Cmd(id, Audit(proposer), rate: 60m), default);
        var self = await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, id, true, Audit(proposer)), default);
        Assert.Empty(_store.Versions);

        var ok = await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, id, true, Audit()), default);
        var twice = await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, id, true, Audit()), default);

        Assert.Equal(created.Value, again.Value);
        Assert.Equal(LoyaltyErrors.DuplicateRequestMismatch, mismatch.Error);
        Assert.Equal(LoyaltyErrors.FourEyesRequired, self.Error);
        Assert.True(ok.IsSuccess);
        Assert.Equal(LoyaltyErrors.AlreadyDecided, twice.Error);
        var current = await _store.Current(Tenant, default);
        Assert.Equal(1, current.Version);
        Assert.Equal(50m, current.TryPerPoint);
        Assert.Equal(12, current.ExpiryMonths);
    }

    [Fact]
    public async Task KK2_stale_proposal_cannot_be_approved_but_can_be_rejected()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await Propose().Handle(Cmd(first, Audit()), default);
        await Propose().Handle(Cmd(second, Audit(), rate: 70m), default);
        await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, first, true, Audit()), default);

        var stale = await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, second, true, Audit()), default);
        var reject = await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, second, false, Audit()), default);

        Assert.Equal(LoyaltyErrors.RuleProposalStale, stale.Error);
        Assert.True(reject.IsSuccess);
        Assert.Equal(50m, (await _store.Current(Tenant, default)).TryPerPoint);
    }

    [Theory]
    [InlineData(0, 10, 100, 1, 2, 3, 0)]
    [InlineData(10.123, 10, 100, 1, 2, 3, 0)]
    [InlineData(10, 0, 100, 1, 2, 3, 0)]
    [InlineData(10, 200, 100, 1, 2, 3, 0)]
    [InlineData(10, 1, 100, 0, 2, 3, 0)]
    [InlineData(10, 1, 100, 5, 5, 6, 0)]
    [InlineData(10, 1, 100, 1, 2, 3, 121)]
    [InlineData(10, 1, 100, 1, 2, 3, -1)]
    public async Task KK3_invalid_rule_sets_are_refused(double rate, long min, long max, long s, long g, long p, int months)
    {
        var result = await Propose().Handle(Cmd(Guid.NewGuid(), Audit(), (decimal)rate, min, max, s, g, p, months), default);

        Assert.Equal(LoyaltyErrors.InvalidRuleSet, result.Error);
    }

    [Fact]
    public async Task KK4_earning_event_detail_carries_rule_version_and_rate()
    {
        await Activate();
        var rules = await _store.Current(Tenant, default);
        var account = LoyaltyAccount.Open(Tenant, Player);

        account.EarnFromRating(Guid.NewGuid(), rules.PointsFor(1_000m), Audit(), Now, rules.EarningBasis);

        Assert.Equal(20, account.Balance); // 1000 / 50
        Assert.Contains("kural v1: 50 TRY = 1 puan", account.PendingChanges.Single().Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KK5_redeem_bounds_apply_to_comp_request_and_are_reread_on_approval()
    {
        await Activate(); // 10..5000
        var players = new FakePlayers();
        var requests = new FakeRequests();
        var request = new RequestCompHandler(requests, players, _store, _uow, _clock);

        var tooLow = await request.Handle(new RequestCompCommand(Tenant, Guid.NewGuid(), Player, 9, "Bar", Audit()), default);
        var tooHigh = await request.Handle(new RequestCompCommand(Tenant, Guid.NewGuid(), Player, 5_001, "Bar", Audit()), default);
        var ok = await request.Handle(new RequestCompCommand(Tenant, Guid.NewGuid(), Player, 20, "Bar", Audit()), default);

        var tighter = Guid.NewGuid();
        await Propose().Handle(Cmd(tighter, Audit(), min: 50), default);
        await Decide().Handle(new DecideLoyaltyRulesCommand(Tenant, tighter, true, Audit()), default);
        var approve = await new DecideCompHandler(requests, _accounts, players, _store, _uow, _clock)
            .Handle(new DecideCompCommand(Tenant, ok.Value, true, Audit()), default);

        Assert.Equal(LoyaltyErrors.RedeemOutOfBounds, tooLow.Error);
        Assert.Equal(LoyaltyErrors.RedeemOutOfBounds, tooHigh.Error);
        Assert.Equal(LoyaltyErrors.RedeemOutOfBounds, approve.Error);
    }

    [Fact]
    public void KK6_tier_follows_custom_thresholds_and_expiry_never_lowers_tier()
    {
        var thresholds = new TierThresholds(500, 2_000, 10_000);
        var account = LoyaltyAccount.Open(Tenant, Player);
        account.EarnFromRating(Guid.NewGuid(), 2_500, Audit(), Now.AddMonths(-20));

        Assert.Equal(Tier.Gold, account.TierUnder(thresholds));
        Assert.Equal(Tier.Silver, account.Tier);

        account.ExpireBefore(Guid.NewGuid(), Now, Audit(), Now, "test");

        Assert.Equal(0, account.Balance);
        Assert.Equal(Tier.Gold, account.TierUnder(thresholds));
    }

    [Fact]
    public async Task KK7_expiry_takes_unspent_old_points_oldest_first_and_second_run_is_noop()
    {
        await Activate(months: 12);
        var account = _accounts.Add(Player);
        account.EarnFromRating(Guid.NewGuid(), 100, Audit(), Now.AddMonths(-14)); // eski
        account.EarnFromRating(Guid.NewGuid(), 50, Audit(), Now.AddMonths(-2)); // yeni
        account.Redeem(Guid.NewGuid(), 30, Audit(), Now.AddMonths(-1)); // eskiden düşülmüş sayılır
        var day = new DateOnly(2026, 12, 3);

        var first = await Expire().Handle(new ExpirePointsCommand(Tenant, day, 10, Audit()), default);
        var second = await Expire().Handle(new ExpirePointsCommand(Tenant, day, 10, Audit()), default);

        Assert.Equal(70, first.Value.PointsExpired);
        Assert.Equal(0, second.Value.PointsExpired);
        Assert.Equal(50, account.Balance);
        Assert.Single(account.Entries, e => e.Kind == PointsEntryKind.Expired);
        Assert.Equal(ExpiryRun.IdFor(Tenant, day), account.Entries.Single(e => e.Kind == PointsEntryKind.Expired).SourceId);
    }

    [Fact]
    public async Task KK7_expiry_batches_commit_separately_and_resume_after_interruption()
    {
        await Activate(months: 12);
        for (var i = 0; i < 5; i++)
        {
            _accounts.Add(Guid.NewGuid()).EarnFromRating(Guid.NewGuid(), 10, Audit(), Now.AddMonths(-20));
        }

        _uow.FailAtCommit = _uow.Commits + 2; // ikinci parti yarıda kesilir
        await Assert.ThrowsAsync<InvalidOperationException>(() => Expire().Handle(new ExpirePointsCommand(Tenant, new DateOnly(2026, 12, 3), 2, Audit()), default));
        _accounts.RollbackUncommitted();
        Assert.Equal(2, _accounts.Items.Count(a => a.Balance == 0)); // yalnız ilk parti kalıcı

        _uow.FailAtCommit = 0;
        var rerun = await Expire().Handle(new ExpirePointsCommand(Tenant, new DateOnly(2026, 12, 3), 2, Audit()), default);

        Assert.Equal(3, rerun.Value.AccountsExpired);
        Assert.All(_accounts.Items, a => Assert.Equal(0, a.Balance));
        Assert.True(_uow.Commits >= 4);
    }

    [Fact]
    public async Task KK7_future_day_refused_and_zero_months_does_nothing()
    {
        var future = await Expire().Handle(new ExpirePointsCommand(Tenant, new DateOnly(2026, 12, 5), 10, Audit()), default);
        _accounts.Add(Player).EarnFromRating(Guid.NewGuid(), 10, Audit(), Now.AddYears(-5));
        var off = await Expire().Handle(new ExpirePointsCommand(Tenant, new DateOnly(2026, 12, 3), 10, Audit()), default);

        Assert.Equal(LoyaltyErrors.ExpiryDateInFuture, future.Error);
        Assert.Equal(0, off.Value.PointsExpired);
        Assert.Equal(10, _accounts.Items.Single().Balance);
    }

    [Fact]
    public void Property_balance_equals_sum_of_entries_under_random_operations()
    {
        var random = new Random(42);
        var account = LoyaltyAccount.Open(Tenant, Player);
        for (var i = 0; i < 500; i++)
        {
            var at = Now.AddDays(-random.Next(0, 900));
            switch (random.Next(4))
            {
                case 0: account.EarnFromRating(Guid.NewGuid(), random.Next(1, 200), Audit(), at); break;
                case 1: account.Redeem(Guid.NewGuid(), random.Next(1, 100), Audit(), at); break;
                case 2: account.Adjust(Guid.NewGuid(), random.Next(-50, 50), Audit(), at); break;
                default: account.ExpireBefore(Guid.NewGuid(), Now.AddMonths(-random.Next(1, 24)), Audit(), at, "p"); break;
            }

            Assert.True(account.Balance >= 0);
            Assert.Equal(account.Entries.Sum(e => e.Points), account.Balance);
        }
    }

    private sealed class FakeRuleStore : ILoyaltyRuleStore
    {
        private readonly Dictionary<Guid, LoyaltyRulesProposal> _proposals = [];

        public List<LoyaltyRules> Versions { get; } = [];

        public Task<LoyaltyRules> Current(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult(Versions.Count == 0 ? LoyaltyRules.Default : Versions[^1]);

        public Task<LoyaltyRules?> Get(TenantId tenantId, int version, CancellationToken ct) =>
            Task.FromResult(version == 0 ? LoyaltyRules.Default : Versions.SingleOrDefault(v => v.Version == version));

        public Task<LoyaltyRulesProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct) =>
            Task.FromResult(_proposals.GetValueOrDefault(proposalId));

        public void Add(LoyaltyRulesProposal proposal) => _proposals[proposal.Id] = proposal;

        public void Publish(TenantId tenantId, LoyaltyRules rules, int version, Guid proposalId, UserId approvedBy, DateTimeOffset at) =>
            Versions.Add(rules.WithVersion(version));
    }

    private sealed class FakeAccounts : ILoyaltyAccountRepository
    {
        public List<LoyaltyAccount> Items { get; } = [];

        public Task<LoyaltyAccount?> Get(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(a => a.PlayerId == playerId));

        void ILoyaltyAccountRepository.Add(LoyaltyAccount account) => Items.Add(account);

        public LoyaltyAccount Add(Guid playerId)
        {
            var account = LoyaltyAccount.Open(Tenant, playerId);
            Items.Add(account);
            return account;
        }

        /// <summary>Commit edilmemiş (yarıda kalan parti) süre dolumlarını geri alır.</summary>
        public void RollbackUncommitted()
        {
            for (var i = 0; i < Items.Count; i++)
            {
                if (Items[i].PendingChanges.Count > 0)
                {
                    Items[i] = LoyaltyAccount.Restore(Tenant, Items[i].PlayerId, Items[i].Entries.Where(e => e.Kind != PointsEntryKind.Expired || Committed.Contains(e.Id)));
                }
            }
        }

        public HashSet<Guid> Committed { get; } = [];
    }

    private sealed class FakeCandidates(FakeAccounts accounts) : IExpiryCandidates
    {
        public Task<IReadOnlyList<Guid>> PlayersDue(TenantId tenantId, DateTimeOffset cutoff, Guid runId, Guid? afterPlayerId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(accounts.Items
                .Where(a => a.Entries.Any(e => e.Kind == PointsEntryKind.Earned && e.At < cutoff) && a.Entries.All(e => !(e.Kind == PointsEntryKind.Expired && e.SourceId == runId)))
                .Select(a => a.PlayerId).Where(id => afterPlayerId is null || id.CompareTo(afterPlayerId.Value) > 0).OrderBy(id => id).Take(take).ToList());
    }

    private sealed class FakeUow(FakeAccounts accounts) : ILoyaltyUnitOfWork
    {
        public int Commits { get; private set; }

        public int FailAtCommit { get; set; }

        public Task Commit(CancellationToken ct)
        {
            Commits++;
            if (FailAtCommit == Commits)
            {
                throw new InvalidOperationException("kesinti");
            }

            accounts.Committed.UnionWith(accounts.Items.SelectMany(a => a.Entries).Select(e => e.Id));

            return Task.CompletedTask;
        }

        public void Release()
        {
        }
    }

    private sealed class FakeRequests : IApprovalRequestRepository
    {
        private readonly List<CompRequest> _comps = [];

        public Task<CompRequest?> GetComp(TenantId tenantId, Guid requestId, CancellationToken ct) => Task.FromResult(_comps.SingleOrDefault(r => r.Id == requestId));

        public Task<PointsAdjustmentRequest?> GetAdjustment(TenantId tenantId, Guid requestId, CancellationToken ct) => Task.FromResult<PointsAdjustmentRequest?>(null);

        public void Add(CompRequest request) => _comps.Add(request);

        public void Add(PointsAdjustmentRequest request)
        {
        }
    }

    private sealed class FakePlayers : IPlayerStatusQuery
    {
        public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult<PlayerStatusDto?>(new PlayerStatusDto(playerId, "P1", false));
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
