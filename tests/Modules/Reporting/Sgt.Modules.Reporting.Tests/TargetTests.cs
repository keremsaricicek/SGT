using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application;
using Sgt.Modules.Reporting.Application.Panel;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Targets;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Tests;

public sealed class TargetTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero); // Cuma
    private static readonly AuditContext Maker = Audit();
    private static readonly AuditContext Checker = Audit();

    [Fact]
    public async Task KK8_four_eyes_proposer_cannot_approve_but_another_user_can()
    {
        var repo = new FakeTargets();
        var propose = new ProposeTargetHandler(repo, new FakeOutbox(), new FakeUow(), new MutableClock(Now));
        var id = Guid.NewGuid();
        var created = await propose.Handle(new ProposeTargetCommand(Tenant, id, TargetPeriod.Daily, TargetKind.WinTarget, "try", 10_000m, "Aralık hedefi", Maker), default);
        Assert.True(created.IsSuccess);

        var outbox = new FakeOutbox();
        var decide = new DecideTargetHandler(repo, outbox, new FakeUow(), new MutableClock(Now));
        var self = await decide.Handle(new DecideTargetCommand(Tenant, id, true, Maker), default);
        var other = await decide.Handle(new DecideTargetCommand(Tenant, id, true, Checker), default);
        var again = await decide.Handle(new DecideTargetCommand(Tenant, id, false, Checker), default);

        Assert.Equal(FourEyesDecision.SameUser, self.Error);
        Assert.True(other.IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, again.Error);
        Assert.Single(outbox.Events);
        var active = Assert.Single(await repo.Active(Tenant, default));
        Assert.Equal(("TRY", 10_000m), (active.Currency, active.Amount));
    }

    [Fact]
    public async Task KK7_validation_rejects_bad_currency_amount_and_note()
    {
        var propose = new ProposeTargetHandler(new FakeTargets(), new FakeOutbox(), new FakeUow(), new MutableClock(Now));

        Task<Result<Guid>> Try(string cur, decimal amount, string? note) =>
            propose.Handle(new ProposeTargetCommand(Tenant, Guid.NewGuid(), TargetPeriod.Weekly, TargetKind.LossBudget, cur, amount, note, Maker), default);

        Assert.Equal(ReportingErrors.UnsupportedCurrency, (await Try("JPY", 1m, "x")).Error);
        Assert.Equal(ReportingErrors.InvalidAmount, (await Try("TRY", 0m, "x")).Error);
        Assert.Equal(ReportingErrors.InvalidAmount, (await Try("TRY", 1.234m, "x")).Error);
        Assert.Equal(ReportingErrors.NoteRequired, (await Try("TRY", 1m, " ")).Error);
        Assert.Equal(ReportingErrors.InvalidAmount, (await Try("TRY", PerformanceTargetProposal.MaxAmount + 0.01m, "x")).Error);
        Assert.True((await Try("TRY", PerformanceTargetProposal.MaxAmount, "x")).IsSuccess);
    }

    [Fact]
    public async Task KK8_same_request_id_is_idempotent_and_different_payload_conflicts()
    {
        var repo = new FakeTargets();
        var propose = new ProposeTargetHandler(repo, new FakeOutbox(), new FakeUow(), new MutableClock(Now));
        var id = Guid.NewGuid();
        var first = await propose.Handle(new ProposeTargetCommand(Tenant, id, TargetPeriod.Daily, TargetKind.WinTarget, "TRY", 5m, "a", Maker), default);
        var same = await propose.Handle(new ProposeTargetCommand(Tenant, id, TargetPeriod.Daily, TargetKind.WinTarget, "TRY", 5m, "a", Maker), default);
        var other = await propose.Handle(new ProposeTargetCommand(Tenant, id, TargetPeriod.Daily, TargetKind.WinTarget, "TRY", 6m, "a", Maker), default);

        Assert.Equal(first.Value, same.Value);
        Assert.Equal(ReportingErrors.DuplicateKeyMismatch, other.Error);
    }

    [Fact]
    public async Task KK8_second_pending_proposal_for_the_same_key_is_refused_until_the_first_is_decided()
    {
        var repo = new FakeTargets();
        var propose = new ProposeTargetHandler(repo, new FakeOutbox(), new FakeUow(), new MutableClock(Now));
        var first = Guid.NewGuid();

        Task<Result<Guid>> Try(Guid id, string currency = "TRY") =>
            propose.Handle(new ProposeTargetCommand(Tenant, id, TargetPeriod.Daily, TargetKind.WinTarget, currency, 5m, "a", Maker), default);

        Assert.True((await Try(first)).IsSuccess);
        Assert.Equal(ReportingErrors.PendingProposalExists, (await Try(Guid.NewGuid())).Error);
        Assert.True((await Try(Guid.NewGuid(), "EUR")).IsSuccess);
        await new DecideTargetHandler(repo, new FakeOutbox(), new FakeUow(), new MutableClock(Now)).Handle(new DecideTargetCommand(Tenant, first, true, Checker), default);
        Assert.True((await Try(Guid.NewGuid())).IsSuccess);
    }

    [Fact]
    public async Task KK8_decision_is_tenant_scoped()
    {
        var repo = new FakeTargets();
        var id = Guid.NewGuid();
        await new ProposeTargetHandler(repo, new FakeOutbox(), new FakeUow(), new MutableClock(Now))
            .Handle(new ProposeTargetCommand(Tenant, id, TargetPeriod.Daily, TargetKind.WinTarget, "TRY", 5m, "a", Maker), default);

        var result = await new DecideTargetHandler(repo, new FakeOutbox(), new FakeUow(), new MutableClock(Now))
            .Handle(new DecideTargetCommand(new TenantId(Guid.NewGuid()), id, true, Checker), default);

        Assert.Equal(ReportingErrors.TargetNotFound, result.Error);
    }

    [Fact]
    public async Task KK6_panel_compares_daily_and_weekly_actuals_to_targets_and_raises_alerts()
    {
        var repo = new FakeTargets();
        repo.Approve(TargetPeriod.Daily, TargetKind.WinTarget, "TRY", 1_000m);
        repo.Approve(TargetPeriod.Weekly, TargetKind.WinTarget, "TRY", 10_000m);
        repo.Approve(TargetPeriod.Daily, TargetKind.LossBudget, "EUR", 100m);
        var floor = new FixedFloor(new DailyFloorSummary(0, [new LiveCurrencyTotals("TRY", 0m, 1_500m), new LiveCurrencyTotals("EUR", 0m, -250m)], []));
        var clock = new MutableClock(Now);
        var handler = new GetManagementPanelHandler(floor, new FixedCage(new DailyCageSummary(0, 0, 0, [])), repo, new ReportCache(clock), clock);

        var panel = (await handler.Handle(new GetManagementPanelQuery(Tenant, null), default)).Value;

        Assert.Equal(new DateOnly(2026, 11, 30), panel.WeekStart); // Pazartesi; Pzt-Cuma 5 gün
        var daily = panel.Rows.Single(r => r.Period == "Daily" && r.Kind == "WinTarget");
        Assert.Equal((1_500m, 150m, "Reached"), (daily.Actual, daily.Percent, daily.Status));
        var weekly = panel.Rows.Single(r => r.Period == "Weekly");
        Assert.Equal((7_500m, 75m, "Behind"), (weekly.Actual, weekly.Percent, weekly.Status));
        var loss = panel.Rows.Single(r => r.Kind == "LossBudget");
        Assert.Equal((250m, "Exceeded"), (loss.Actual, loss.Status));
        Assert.Equal(["LossBudgetExceeded", "WinTargetReached"], panel.Alerts.Select(a => a.AlertKind).Order());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-93)]
    public async Task KK6_date_outside_range_is_rejected(int offsetDays)
    {
        var clock = new MutableClock(Now);
        var handler = new GetManagementPanelHandler(new FixedFloor(new DailyFloorSummary(0, [], [])), new FixedCage(new DailyCageSummary(0, 0, 0, [])), new FakeTargets(), new ReportCache(clock), clock);

        var result = await handler.Handle(new GetManagementPanelQuery(Tenant, new DateOnly(2026, 12, 4).AddDays(offsetDays)), default);

        Assert.Equal(ReportingErrors.DateOutOfRange, result.Error);
    }

    private static AuditContext Audit() => new(new UserId(Guid.NewGuid()), "T1", ReasonCode.Of("TARGET"), Guid.NewGuid());

    private sealed class FakeOutbox : IReportingOutbox
    {
        public List<IIntegrationEvent> Events { get; } = [];

        public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
    }

    private sealed class FakeUow : IReportingUnitOfWork
    {
        public Task Commit(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeTargets : ITargetRepository
    {
        private readonly List<PerformanceTargetProposal> _all = [];

        public void Approve(TargetPeriod period, TargetKind kind, string currency, decimal amount)
        {
            var p = PerformanceTargetProposal.Propose(Guid.NewGuid(), Tenant, period, kind, currency, amount, "n", Maker, Now).Value;
            p.Decide(true, Checker, Now);
            _all.Add(p);
        }

        public Task<PerformanceTargetProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct) =>
            Task.FromResult(_all.SingleOrDefault(p => p.TenantId == tenantId && p.Id == proposalId));

        public void Add(PerformanceTargetProposal proposal) => _all.Add(proposal);

        public Task<bool> HasPending(TenantId tenantId, TargetPeriod period, TargetKind kind, string currency, CancellationToken ct) =>
            Task.FromResult(_all.Any(p => p.TenantId == tenantId && p.Period == period && p.Kind == kind && p.Currency == currency && p.Decision.IsPending));

        public void SaveDecision(PerformanceTargetProposal proposal)
        {
        }

        public Task<IReadOnlyList<ActiveTarget>> Active(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ActiveTarget>>(_all
                .Where(p => p.TenantId == tenantId && p.Decision.Status == DecisionStatus.Approved)
                .GroupBy(p => (p.Period, p.Kind, p.Currency))
                .Select(g => g.OrderByDescending(p => p.Decision.DecidedAt).First())
                .Select(p => new ActiveTarget(p.Period, p.Kind, p.Currency, p.Amount, p.Decision.DecidedAt!.Value)).ToList());

        public Task<IReadOnlyList<TargetProposalView>> List(TenantId tenantId, TargetProposalFilter filter, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<TargetProposalView>>([]);
    }
}
