using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Finans denetimi F4: GamingFloor chip getirme/çekme (Adjustment) Finance'te dört gözlü işleme bağlanır; değer ancak onayda deftere girer.</summary>
public sealed class ChipAdjustmentTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly Guid PlayerId = CashierShiftTests.Player;
    private static readonly UserId Inspector = UserId.New();
    private static readonly UserId Approver = UserId.New();

    private readonly PlayerAccountHandlerTests.Repo _accounts = new();
    private readonly PlayerAccountHandlerTests.Players _players = new();
    private readonly PlayerAccountHandlerTests.Uow _uow = new();
    private readonly RejectedFake _rejects = new();
    private readonly InboxFake _inbox = new();

    [Fact]
    public async Task Bringing_chips_creates_a_pending_request_and_value_enters_the_ledger_only_on_second_persons_approval()
    {
        var e = Event(2_000m);
        await Consumer().Handle(e, default);
        await Consumer().Handle(e, default); // aynı olay
        await Consumer().Handle(e with { EventId = Guid.NewGuid() }, default); // aynı istek: işlem anahtarı

        var tx = Assert.Single(_accounts.Transactions);
        Assert.Equal((e.RequestId, AccountTransactionKind.ChipAdjustment, 2_000m, DecisionStatus.Pending), (tx.Id, tx.Kind, tx.Amount, tx.Decision.Status));
        Assert.Empty(tx.Entries);
        Assert.Equal(0m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));

        Assert.Equal(FourEyesDecision.SameUser, (await Decide(e.RequestId, true, Inspector)).Error);
        Assert.True((await Decide(e.RequestId, true, Approver)).IsSuccess);

        Assert.Equal(DecisionStatus.Approved, tx.Decision.Status);
        Assert.Contains(tx.Entries, x => x is { Holder: AccountHolder.Player, Amount: 2_000m });
        Assert.Contains(tx.Entries, x => x is { Holder: AccountHolder.Outside, Amount: -2_000m });
        Assert.Equal(2_000m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
        Assert.True((await Decide(e.RequestId, false, Approver)).IsFailure); // tek seferlik karar
        Assert.Empty(_rejects.Items);
    }

    [Fact]
    public async Task Taking_chips_needs_the_balance_at_approval_and_rejection_leaves_the_account_untouched()
    {
        var take = Event(-500m);
        await Consumer().Handle(take, default);

        Assert.Equal(FinanceErrors.AccountInsufficient, (await Decide(take.RequestId, true, Approver)).Error);
        Assert.True((await Decide(take.RequestId, false, Approver)).IsSuccess);
        Assert.Equal(DecisionStatus.Rejected, _accounts.Transactions.Single().Decision.Status);
        Assert.Equal(0m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));

        var bring = Event(900m);
        await Consumer().Handle(bring, default);
        await Decide(bring.RequestId, true, Approver);
        var take2 = Event(-500m);
        await Consumer().Handle(take2, default);
        Assert.True((await Decide(take2.RequestId, true, Approver)).IsSuccess);
        Assert.Equal(400m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
    }

    [Fact]
    public async Task Restricted_player_cannot_bring_chips_but_taking_is_allowed_and_non_adjustment_events_are_ignored()
    {
        _players.Restricted = true;
        var bring = Event(100m);
        await Consumer().Handle(bring, default);
        await Consumer().Handle(Event(300m) with { Kind = "Hand" }, default);

        var rejected = Assert.Single(_rejects.Items);
        Assert.Equal((RejectedHandStatus.Rejected, "Finance.PlayerRestricted", RejectedHandResult.AdjustmentKind), (rejected.Status, rejected.ErrorCode, rejected.Kind));
        Assert.Empty(_accounts.Transactions);

        await Consumer().Handle(Event(-50m), default);
        Assert.Single(_accounts.Transactions);
    }

    [Fact]
    public async Task Approval_rereads_restriction_for_bringing_chips()
    {
        var bring = Event(100m);
        await Consumer().Handle(bring, default);
        _players.Restricted = true;

        Assert.Equal(FinanceErrors.PlayerRestricted, (await Decide(bring.RequestId, true, Approver)).Error);
        Assert.True((await Decide(bring.RequestId, false, Approver)).IsSuccess);
    }

    private Task<Result> Decide(Guid id, bool approve, UserId by) =>
        new DecideChipAdjustmentHandler(_accounts, _players, new PlayerAccountHandlerTests.Policy(), _uow, new PlayerAccountHandlerTests.Clock())
            .Handle(new DecideChipAdjustmentCommand(Tenant, id, approve, new AuditContext(by, "MUDUR-1", ReasonCode.Of("CHIPADJ"), Guid.NewGuid())), default);

    private ChipAdjustmentConsumer Consumer() => new(
        new RequestChipAdjustmentHandler(_accounts, _players, new PlayerAccountHandlerTests.Policy(), _uow, new PlayerAccountHandlerTests.Clock()),
        _rejects, _inbox, _uow, new PlayerAccountHandlerTests.Clock());

    private static PlayerChipsChangedV1 Event(decimal delta) => new(
        Guid.NewGuid(), Guid.NewGuid(), CashierShiftTests.Now, Tenant, new AuditContext(Inspector, "INSP-1", ReasonCode.Of("CHIPS"), Guid.NewGuid()),
        Guid.NewGuid(), Guid.NewGuid(), PlayerId, Guid.NewGuid(), "BJ-1", "TRY", 3, "Adjustment", 0m, delta, 1_000m, 100m, 1);

    private sealed class RejectedFake : IRejectedHandRepository
    {
        public List<RejectedHandResult> Items { get; } = [];

        public Task<bool> Exists(TenantId tenantId, Guid requestId, CancellationToken ct) => Task.FromResult(Items.Any(r => r.RequestId == requestId));

        public Task<RejectedHandResult?> Get(TenantId tenantId, Guid requestId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(r => r.RequestId == requestId));

        public void Add(RejectedHandResult rejected) => Items.Add(rejected);

        public Task Resolve(RejectedHandResult original, RejectedHandStatus status, string? errorCode, AuditContext audit, DateTimeOffset at, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class InboxFake : IFinanceInbox
    {
        private readonly HashSet<(Guid, string)> _seen = [];

        public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_seen.Contains((eventId, handler)));

        public void MarkProcessed(Guid eventId, string handler) => _seen.Add((eventId, handler));
    }
}
