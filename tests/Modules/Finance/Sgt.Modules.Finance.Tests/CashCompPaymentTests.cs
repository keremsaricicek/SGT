using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.CashComps;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 019 KK1: nakit comp ödemesi kasiyer çekmecesinden; eşik üstü dört göz; idempotent; kısıt ve limitler.</summary>
public sealed class CashCompPaymentTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly UserId Cashier = CashierShiftTests.Cashier;
    private static readonly UserId Manager = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;

    private readonly CashCompPayoutTests.FakePayouts _payouts = new();
    private readonly Shifts _shifts = new();
    private readonly Players _players = new();
    private readonly Policies _policies = new();
    private readonly Totals _totals = new();
    private readonly Uow _uow = new();
    private readonly CashierShift _shift = CashierShiftTests.OpenShift();

    public CashCompPaymentTests()
    {
        _shifts.Items.Add(_shift);
        _policies.Policy = CompPayoutPolicy.Default with { ApprovalThresholdTry = 8_000m };
    }

    [Fact]
    public async Task Below_threshold_cashier_pays_from_drawer_in_one_step_and_replay_returns_stored_result()
    {
        var comp = Add("Cash", "TRY", 7_000m, 7_000m);

        var paid = await Pay(comp, Cashier);
        var again = await Pay(comp, Cashier);

        Assert.Equal("Paid", paid.Value.Status);
        Assert.Equal(paid.Value, again.Value);
        Assert.Equal(3_000m, _shift.Balance(Instrument.Cash, "TRY"));
        var tx = Assert.Single(_shift.Transactions);
        Assert.Equal(CageTransactionType.CashCompPayout, tx.Type);
        Assert.Contains(tx.Entries, e => e is { Account: LedgerAccount.Drawer, Amount: -7_000m });
        Assert.Contains(tx.Entries, e => e is { Account: LedgerAccount.CompPayout, Amount: 7_000m });
        Assert.Equal(1, _uow.Commits);
        Assert.Equal(CashCompChangeKind.Paid, Assert.Single(_payouts.Items.Single().PendingChanges).Kind);
    }

    [Fact]
    public async Task Only_shift_owner_pays_and_drawer_must_have_cash()
    {
        var comp = Add("Cash", "TRY", 5_000m, 5_000m);
        var big = Add("Cashback", "EUR", 600m, 24_000m); // çekmecede 500 EUR var

        _policies.Policy = CompPayoutPolicy.Default with { ApprovalThresholdTry = 100_000m };
        Assert.Equal(FinanceErrors.NotShiftOwner, (await Pay(comp, Manager)).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer, (await Pay(big, Cashier)).Error);
        Assert.Empty(_shift.Transactions);
        Assert.Equal(0, _uow.Commits);
    }

    [Fact]
    public async Task At_threshold_request_waits_for_another_user_and_approval_pays_drawer()
    {
        var comp = Add("Cash", "TRY", 9_000m, 9_000m);

        var requested = await Pay(comp, Cashier);
        Assert.Equal("AwaitingApproval", requested.Value.Status);
        Assert.Empty(_shift.Transactions);

        Assert.Equal(FourEyesDecision.SameUser, (await Decide(comp, true, Cashier)).Error);
        Assert.True((await Decide(comp, true, Manager)).IsSuccess);

        Assert.Equal(CashCompPayoutStatus.Paid, _payouts.Items.Single().Status);
        Assert.Equal(Manager, _payouts.Items.Single().PaidAudit!.Actor);
        Assert.Equal(-9_000m, Assert.Single(_shift.Transactions).Entries.Single(e => e.Account == LedgerAccount.Drawer).Amount);
        Assert.True((await Decide(comp, true, Manager)).IsSuccess); // aynı kişinin aynı onayı tekrarı: idempotent, ikinci ödeme yok
        Assert.Single(_shift.Transactions);
        Assert.Equal(FinanceErrors.CashCompNotAwaiting, (await Decide(comp, false, Manager)).Error); // ödenmişi reddetmek hâlâ hata
        Assert.Equal(FinanceErrors.CashCompNotAwaiting, (await Decide(comp, true, new UserId(Guid.NewGuid()))).Error); // başka kişinin onayı değil
        Assert.Equal("Paid", (await Pay(comp, Cashier)).Value.Status); // aynı istek tekrarı
    }

    [Fact]
    public async Task Rejected_approval_returns_to_pending_and_leaves_drawer_untouched()
    {
        var comp = Add("Cash", "TRY", 9_000m, 9_000m);
        await Pay(comp, Cashier);

        Assert.Equal(FourEyesDecision.SameUser, (await Decide(comp, false, Cashier)).Error);
        Assert.True((await Decide(comp, false, Manager)).IsSuccess);

        var payout = _payouts.Items.Single();
        Assert.Equal((CashCompPayoutStatus.Pending, null), (payout.Status, payout.ShiftId));
        Assert.Empty(_shift.Transactions);
        Assert.Contains(payout.PendingChanges, c => c.Kind == CashCompChangeKind.Rejected);
    }

    [Fact]
    public async Task Approval_rereads_restriction_drawer_and_shift_state()
    {
        var comp = Add("Cash", "TRY", 9_000m, 9_000m);
        await Pay(comp, Cashier);

        _players.Restricted = true;
        Assert.Equal(FinanceErrors.PlayerRestricted, (await Decide(comp, true, Manager)).Error);
        _players.Restricted = false;
        _shift.Close(
            [new DrawerAmount(Instrument.Cash, "TRY", 10_000m), new DrawerAmount(Instrument.Chips, "TRY", 50_000m), new DrawerAmount(Instrument.Cash, "EUR", 500m)],
            null, CashierShiftTests.Audit(), Now);
        Assert.Equal(FinanceErrors.ShiftClosed, (await Decide(comp, true, Manager)).Error);
        Assert.Equal(CashCompPayoutStatus.AwaitingApproval, _payouts.Items.Single().Status);
    }

    [Fact]
    public async Task Restricted_player_ceiling_and_daily_limit_block_payment()
    {
        var comp = Add("Cash", "TRY", 5_000m, 5_000m);
        _players.Restricted = true;
        Assert.Equal(FinanceErrors.PlayerRestricted, (await Pay(comp, Cashier)).Error);

        _players.Restricted = false;
        _policies.Policy = _policies.Policy with { SingleOperationCeiling = new Dictionary<string, decimal> { ["TRY"] = 4_000m } };
        Assert.Equal(FinanceErrors.AmountAboveCeiling, (await Pay(comp, Cashier)).Error);

        _policies.Policy = CompPayoutPolicy.Default with { ApprovalThresholdTry = 8_000m };
        _totals.PaidToday = 499_000m;
        Assert.Equal(FinanceErrors.DailyPayoutLimit, (await Pay(comp, Cashier)).Error);
        Assert.Empty(_shift.Transactions);
    }

    [Fact]
    public async Task Unknown_comp_and_foreign_requests_are_rejected()
    {
        Assert.Equal(FinanceErrors.CashCompNotFound, (await Pay(Guid.NewGuid(), Cashier)).Error);
        var comp = Add("Cash", "TRY", 9_000m, 9_000m);
        await Pay(comp, Cashier);
        Assert.Equal(FinanceErrors.CashCompNotPayable, (await Pay(comp, Manager)).Error);
    }

    [Fact]
    public void Cash_comp_payout_cannot_be_reversed()
    {
        var shift = CashierShiftTests.OpenShift();
        var id = Guid.NewGuid();
        shift.PayCashComp(id, CashierShiftTests.Player, Money.Of(100m, "TRY"), ownerPays: true, CashierShiftTests.Audit(), Now);

        Assert.Equal(FinanceErrors.CannotReversePayout, shift.Reverse(id, Guid.NewGuid(), CashierShiftTests.Audit(Manager), Now).Error);
    }

    private Guid Add(string kind, string currency, decimal amount, decimal tryAmount)
    {
        var comp = Guid.NewGuid();
        _payouts.Items.Add(CashCompPayout.Receive(
            Tenant, comp, CashierShiftTests.Player, kind, amount, currency, tryAmount / amount, tryAmount, null,
            new AuditContext(Manager, "HOST-1", ReasonCode.Of("COMP"), Guid.NewGuid()), Now, Now).Value);
        return comp;
    }

    private Task<Result<CashCompPayoutResult>> Pay(Guid comp, UserId actor) =>
        new PayCashCompHandler(Gate(), _shifts, _uow, new Clock()).Handle(new PayCashCompCommand(Tenant, comp, _shift.Id, CashierShiftTests.Audit(actor)), default);

    private Task<Result> Decide(Guid comp, bool approve, UserId actor) =>
        new DecideCashCompPayoutHandler(Gate(), _shifts, _uow, new Clock()).Handle(new DecideCashCompPayoutCommand(Tenant, comp, approve, CashierShiftTests.Audit(actor)), default);

    private CompPayoutGate Gate() => new(_payouts, _players, _policies, _totals, new Clock());

    private sealed class Shifts : IShiftRepository
    {
        public List<CashierShift> Items { get; } = [];

        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(s => s.Id == shiftId));

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(false);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) => Task.FromResult<TransactionLookup?>(null);

        public Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) => Task.FromResult<Guid?>(null);

        public void Add(CashierShift shift) => Items.Add(shift);
    }

    private sealed class Players : IPlayerStatusQuery
    {
        public bool Restricted { get; set; }

        public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult<PlayerStatusDto?>(new PlayerStatusDto(playerId, "P000001", Restricted));
    }

    private sealed class Policies : ICompPayoutPolicyProvider
    {
        public CompPayoutPolicy Policy { get; set; } = CompPayoutPolicy.Default;

        public Task<CompPayoutPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(Policy);
    }

    private sealed class Totals : ICashCompPayoutQuery
    {
        public decimal PaidToday { get; set; }

        public Task<IReadOnlyList<CashCompPayoutView>> List(TenantId tenantId, CashCompPayoutFilter filter, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CashCompPayoutView>>([]);

        public Task<decimal> PaidTotalTryBy(TenantId tenantId, UserId cashier, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult(PaidToday);
    }

    private sealed class Uow : IFinanceUnitOfWork
    {
        public int Commits { get; private set; }

        public Task Commit(CancellationToken ct)
        {
            Commits++;
            return Task.CompletedTask;
        }
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
