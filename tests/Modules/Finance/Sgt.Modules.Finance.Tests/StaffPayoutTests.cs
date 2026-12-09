using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.HumanResources.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Denetim 2026-12-05: bordro net ödemesi ve personel avansı Finance'te görünür; nakit açık vardiya + çekmeceden çıkar; tekrar teslimat çift kayıt üretmez.</summary>
public sealed class StaffPayoutTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;

    private readonly CashierShift _shift = CashierShiftTests.OpenShift();
    private readonly Payouts _payouts = new();
    private readonly Inbox _inbox = new();
    private readonly Uow _uow = new();

    [Fact]
    public void PayStaff_takes_cash_out_of_the_drawer_balanced_and_cannot_be_reversed_or_overdrawn()
    {
        var id = Guid.NewGuid();
        var tx = _shift.PayStaff(id, Money.Of(2_500m, "TRY"), CashierShiftTests.Audit(), Now).Value;

        Assert.Equal(7_500m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(0m, tx.Entries.Sum(e => e.Amount));
        Assert.Equal(CageTransactionType.StaffPayout, tx.Type);
        Assert.Equal(FinanceErrors.CannotReversePayout, _shift.Reverse(id, Guid.NewGuid(), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer, _shift.PayStaff(Guid.NewGuid(), Money.Of(50_000m, "TRY"), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.NotShiftOwner, _shift.PayStaff(Guid.NewGuid(), Money.Of(1m, "TRY"), CashierShiftTests.Audit(new UserId(Guid.NewGuid())), Now).Error);
    }

    [Fact]
    public async Task Paid_payroll_creates_one_visible_pending_payout_per_currency_and_replays_are_harmless()
    {
        var e = Payroll(("TRY", 12_000m), ("EUR", 300m), ("GBP", 0m));

        await PayrollConsumer().Handle(e, default);
        await PayrollConsumer().Handle(e, default); // aynı olay: inbox
        await PayrollConsumer().Handle(e with { EventId = Guid.NewGuid() }, default); // aynı koşu, yeni olay kimliği: kayıt kimliği

        Assert.Equal(2, _payouts.Items.Count);
        Assert.All(_payouts.Items, p => Assert.Equal((StaffPayoutStatus.Pending, StaffPayoutKind.Payroll), (p.Status, p.Kind)));
        Assert.Empty(_shift.Transactions); // İK ödeme kaydı kasadan kendiliğinden nakit çıkarmaz
    }

    [Fact]
    public async Task Approved_advance_is_kept_pending_until_a_cashier_pays_it_from_an_open_shift()
    {
        var e = new StaffAdvanceApprovedV1(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.NewGuid(), "E000001", "TRY", 1_000m, 3);
        await new StaffAdvanceApprovedConsumer(Recorder(), _inbox, _uow).Handle(e, default);
        var payout = Assert.Single(_payouts.Items);
        Assert.Equal((StaffPayoutStatus.Pending, StaffPayoutKind.Advance), (payout.Status, payout.Kind));

        var apply = new ApplyStaffPayoutHandler(_payouts, new Shifts(_shift), _uow, new Clock());
        var command = new ApplyStaffPayoutCommand(Tenant, payout.Id, "Cash", _shift.Id, CashierShiftTests.Audit());
        Assert.True((await apply.Handle(command, default)).IsSuccess);
        Assert.True((await apply.Handle(command, default)).IsSuccess); // tekrar: ikinci nakit çıkışı yok

        Assert.Equal(9_000m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
        Assert.Equal((StaffPayoutStatus.Applied, StaffPayoutMethod.Cash), (_payouts.Items.Single().Status, _payouts.Items.Single().Method));
    }

    [Fact]
    public async Task Apply_enforces_shift_for_cash_forbids_it_for_bank_and_refuses_decided_or_unknown_records()
    {
        await PayrollConsumer().Handle(Payroll(("TRY", 500m)), default);
        var id = _payouts.Items.Single().Id;
        var apply = new ApplyStaffPayoutHandler(_payouts, new Shifts(_shift), _uow, new Clock());
        var audit = CashierShiftTests.Audit();

        Assert.Equal(FinanceErrors.StaffPayoutNeedsShift, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, id, "Cash", null, audit), default)).Error);
        Assert.Equal(FinanceErrors.StaffPayoutNeedsShift, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, id, "Bank", _shift.Id, audit), default)).Error);
        Assert.Equal(FinanceErrors.StaffPayoutBadMethod, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, id, "Cheque", null, audit), default)).Error);
        Assert.Equal(FinanceErrors.StaffPayoutNotFound, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, Guid.NewGuid(), "Bank", null, audit), default)).Error);
        Assert.Equal(FinanceErrors.NotShiftOwner, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, id, "Cash", _shift.Id, CashierShiftTests.Audit(new UserId(Guid.NewGuid()))), default)).Error);
        Assert.Equal(StaffPayoutStatus.Pending, _payouts.Items.Single().Status);

        Assert.True((await apply.Handle(new ApplyStaffPayoutCommand(Tenant, id, "Bank", null, audit), default)).IsSuccess);
        Assert.Empty(_shift.Transactions); // banka: çekmece etkilenmez
        Assert.Equal(FinanceErrors.StaffPayoutNotPending, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, id, "Cash", _shift.Id, audit), default)).Error);
    }

    [Fact]
    public async Task Cash_payout_larger_than_the_drawer_is_refused_and_stays_pending()
    {
        await PayrollConsumer().Handle(Payroll(("TRY", 99_000m)), default);
        var apply = new ApplyStaffPayoutHandler(_payouts, new Shifts(_shift), _uow, new Clock());

        var result = await apply.Handle(new ApplyStaffPayoutCommand(Tenant, _payouts.Items.Single().Id, "Cash", _shift.Id, CashierShiftTests.Audit()), default);

        Assert.Equal(FinanceErrors.InsufficientDrawer, result.Error);
        Assert.Equal(StaffPayoutStatus.Pending, _payouts.Items.Single().Status);
    }

    [Theory]
    [InlineData("EURO", 10, "Finance.UnsupportedCurrency")]
    [InlineData("", 10, "Finance.UnsupportedCurrency")]
    [InlineData("JPY", 10, "Finance.UnsupportedCurrency")]
    [InlineData("TRY", -5, "Finance.InvalidAmount")]
    [InlineData("TRY", 10.123, "Finance.InvalidAmount")]
    public async Task Malformed_events_become_rejected_records_never_poison_events(string currency, double amount, string error)
    {
        await PayrollConsumer().Handle(Payroll((currency, (decimal)amount)), default);
        await new StaffAdvanceApprovedConsumer(Recorder(), _inbox, _uow)
            .Handle(new StaffAdvanceApprovedV1(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.NewGuid(), "E1", currency, (decimal)amount, 1), default);

        Assert.Equal(2, _payouts.Items.Count);
        Assert.All(_payouts.Items, p => Assert.Equal((StaffPayoutStatus.Rejected, error), (p.Status, p.ErrorCode)));
    }

    [Fact]
    public async Task Overflowing_amount_is_rejected_with_a_storable_value()
    {
        await PayrollConsumer().Handle(Payroll(("TRY", decimal.MaxValue)), default);

        var rejected = Assert.Single(_payouts.Items);
        Assert.Equal(StaffPayoutStatus.Rejected, rejected.Status);
        Assert.True(Math.Abs(rejected.Amount.Amount) < 1_000_000_000_000_000m);
    }

    [Fact]
    public async Task Approved_handpay_becomes_a_pending_net_payout_that_only_the_handpay_path_pays_in_cash()
    {
        var handpayId = Guid.NewGuid();
        var e = new Sgt.Modules.Slot.Contracts.HandpayApprovedV1(
            Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), handpayId, "SS-001", "Jackpot", "TRY", 1_000m, 20m, 200m, 800m, null);
        var consumer = new HandpayApprovedConsumer(Recorder(), _inbox, _uow);
        await consumer.Handle(e, default);
        await consumer.Handle(e, default);
        await consumer.Handle(e with { EventId = Guid.NewGuid() }, default);

        var payout = Assert.Single(_payouts.Items);
        Assert.Equal((StaffPayoutKind.Handpay, StaffPayoutStatus.Pending, 800m), (payout.Kind, payout.Status, payout.Amount.Amount));
        Assert.Equal(handpayId, payout.SourceId);

        var apply = new ApplyStaffPayoutHandler(_payouts, new Shifts(_shift), _uow, new Clock());
        var audit = CashierShiftTests.Audit();
        Assert.Equal(FinanceErrors.StaffPayoutNotFound, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, payout.Id, "Cash", _shift.Id, audit), default)).Error); // personel yolu
        Assert.Equal(FinanceErrors.StaffPayoutBadMethod, (await apply.Handle(new ApplyStaffPayoutCommand(Tenant, payout.Id, "Bank", null, audit, Scope: StaffPayoutScope.Handpay), default)).Error);
        Assert.True((await apply.Handle(new ApplyStaffPayoutCommand(Tenant, payout.Id, "Cash", _shift.Id, audit, Scope: StaffPayoutScope.Handpay), default)).IsSuccess);
        Assert.True((await apply.Handle(new ApplyStaffPayoutCommand(Tenant, payout.Id, "Cash", _shift.Id, audit, Scope: StaffPayoutScope.Handpay), default)).IsSuccess);

        Assert.Equal(9_200m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
        Assert.Equal(StaffPayoutStatus.Applied, _payouts.Items.Single().Status);
    }

    private StaffPayoutRecorder Recorder() => new(_payouts, new Clock());

    private PayrollPaidConsumer PayrollConsumer() => new(Recorder(), _inbox, _uow);

    private static PayrollPaidV1 Payroll(params (string Currency, decimal Net)[] totals) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.Parse("00000000-0000-0000-0000-0000000000f1"), 2026, 11,
            totals.Select(t => new PayrollTotalDto(t.Currency, 3, t.Net, 0, 0, 0, 0, 0, 0, 0, t.Net)).ToList());

    private sealed class Payouts : IStaffPayoutRepository
    {
        public List<StaffPayout> Items { get; } = [];

        public Task<StaffPayout?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(r => r.Id == id));

        public Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct) => Task.CompletedTask;

        public void Add(StaffPayout payout) => Items.Add(payout);

        public Task MarkApplied(StaffPayout original, StaffPayoutMethod method, Guid? shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
        {
            Items[Items.FindIndex(r => r.Id == original.Id)] = original with { Status = StaffPayoutStatus.Applied, Method = method, ShiftId = shiftId, ResolvedAt = at };
            return Task.CompletedTask;
        }
    }

    private sealed class Shifts(CashierShift shift) : IShiftRepository
    {
        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult<CashierShift?>(shift.Id == shiftId ? shift : null);

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(true);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) => Task.FromResult<TransactionLookup?>(null);

        public Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) => Task.FromResult<Guid?>(shift.Id);

        public void Add(CashierShift s) => throw new NotSupportedException();
    }

    private sealed class Inbox : IFinanceInbox
    {
        private readonly HashSet<(Guid, string)> _seen = [];

        public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_seen.Contains((eventId, handler)));

        public void MarkProcessed(Guid eventId, string handler) => _seen.Add((eventId, handler));
    }

    private sealed class Uow : IFinanceUnitOfWork
    {
        public Task Commit(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
