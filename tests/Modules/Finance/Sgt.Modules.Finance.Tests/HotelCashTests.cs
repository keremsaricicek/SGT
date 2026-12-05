using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.HotelCash;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Hotel.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Otel (S Vista) nakit tahsilat/depozito/iade: yalnız nakit çekmeceye dokunur; açık vardiya yoksa görünür bekleyen kayıt; tekrar teslimat çift kayıt üretmez.</summary>
public sealed class HotelCashTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;

    private readonly CashierShift _shift = CashierShiftTests.OpenShift();
    private readonly Movements _movements = new();
    private readonly Inbox _inbox = new();
    private readonly Uow _uow = new();

    [Fact]
    public void Receipt_and_refund_move_cash_balanced_and_cannot_be_reversed_or_overdrawn()
    {
        var receipt = _shift.ReceiveHotelCash(Guid.NewGuid(), Money.Of(400m, "TRY"), CashierShiftTests.Audit(), Now).Value;
        var refundId = Guid.NewGuid();
        var refund = _shift.RefundHotelCash(refundId, Money.Of(150m, "TRY"), CashierShiftTests.Audit(), Now).Value;

        Assert.Equal(10_250m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(0m, receipt.Entries.Sum(e => e.Amount));
        Assert.Equal(0m, refund.Entries.Sum(e => e.Amount));
        Assert.Equal(FinanceErrors.CannotReverseHotelCash, _shift.Reverse(refundId, Guid.NewGuid(), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer, _shift.RefundHotelCash(Guid.NewGuid(), Money.Of(50_000m, "TRY"), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.NotShiftOwner, _shift.ReceiveHotelCash(Guid.NewGuid(), Money.Of(1m, "TRY"), CashierShiftTests.Audit(new UserId(Guid.NewGuid())), Now).Error);
    }

    [Fact]
    public async Task Cash_payment_with_an_open_shift_goes_to_the_drawer_once_even_if_redelivered()
    {
        var paymentId = Guid.NewGuid();
        var e = Received(paymentId, "Cash", 250m);

        await Receipts(open: true).Handle(e, default);
        await Receipts(open: true).Handle(e, default); // aynı olay: inbox
        await Receipts(open: true).Handle(e with { EventId = Guid.NewGuid() }, default); // aynı ödeme, yeni olay kimliği: hareket kimliği

        Assert.Equal(10_250m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
        var movement = Assert.Single(_movements.Items);
        Assert.Equal((HotelCashStatus.Applied, HotelCashKind.Receipt, _shift.Id), (movement.Status, movement.Kind, movement.ShiftId));
        Assert.Equal(movement.Id, _shift.Transactions.Single().Id);
    }

    [Theory]
    [InlineData("Card")]
    [InlineData("BankTransfer")]
    public async Task Non_cash_payments_never_touch_the_drawer(string method)
    {
        await Receipts(open: true).Handle(Received(Guid.NewGuid(), method, 900m), default);
        await Refunds(open: true).Handle(Refunded(Guid.NewGuid(), method, 900m), default);

        Assert.Empty(_movements.Items);
        Assert.Empty(_shift.Transactions);
    }

    [Fact]
    public async Task Without_an_open_shift_cash_is_kept_as_a_visible_pending_record_and_applied_later_by_the_cashier()
    {
        await Receipts(open: false).Handle(Received(Guid.NewGuid(), "Cash", 300m, deposit: true), default);

        var pending = Assert.Single(_movements.Items);
        Assert.Equal((HotelCashStatus.Pending, true), (pending.Status, pending.IsDeposit));
        Assert.Empty(_shift.Transactions);

        var apply = new ApplyHotelCashHandler(_movements, new Shifts(_shift, open: true), _uow, new Clock());
        var command = new ApplyHotelCashCommand(Tenant, pending.Id, _shift.Id, CashierShiftTests.Audit());
        Assert.True((await apply.Handle(command, default)).IsSuccess);
        Assert.True((await apply.Handle(command, default)).IsSuccess); // tekrar: ikinci giriş yok

        Assert.Equal(10_300m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
        Assert.Equal(HotelCashStatus.Applied, _movements.Items.Single().Status);
        Assert.Equal(FinanceErrors.HotelCashNotFound, (await apply.Handle(command with { MovementId = Guid.NewGuid() }, default)).Error);
    }

    [Fact]
    public async Task Cash_refund_leaves_the_drawer_and_when_the_drawer_is_short_it_stays_pending()
    {
        await Refunds(open: true).Handle(Refunded(Guid.NewGuid(), "Cash", 200m), default);
        Assert.Equal(9_800m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal((HotelCashKind.Refund, HotelCashStatus.Applied), (_movements.Items.Single().Kind, _movements.Items.Single().Status));

        await Refunds(open: true).Handle(Refunded(Guid.NewGuid(), "Cash", 99_000m), default);
        var short_ = _movements.Items.Last();
        Assert.Equal(HotelCashStatus.Pending, short_.Status);
        Assert.Equal(9_800m, _shift.Balance(Instrument.Cash, "TRY"));

        var apply = new ApplyHotelCashHandler(_movements, new Shifts(_shift, open: true), _uow, new Clock());
        Assert.Equal(FinanceErrors.InsufficientDrawer, (await apply.Handle(new ApplyHotelCashCommand(Tenant, short_.Id, _shift.Id, CashierShiftTests.Audit()), default)).Error);
        Assert.Equal(HotelCashStatus.Pending, _movements.Items.Last().Status);
    }

    [Fact]
    public async Task Apply_is_refused_for_other_cashiers_and_for_already_decided_records()
    {
        await Receipts(open: false).Handle(Received(Guid.NewGuid(), "Cash", 50m), default);
        var id = _movements.Items.Single().Id;
        var apply = new ApplyHotelCashHandler(_movements, new Shifts(_shift, open: true), _uow, new Clock());

        Assert.Equal(FinanceErrors.NotShiftOwner, (await apply.Handle(new ApplyHotelCashCommand(Tenant, id, _shift.Id, CashierShiftTests.Audit(new UserId(Guid.NewGuid()))), default)).Error);
        Assert.True((await apply.Handle(new ApplyHotelCashCommand(Tenant, id, _shift.Id, CashierShiftTests.Audit()), default)).IsSuccess);
        Assert.Equal(FinanceErrors.HotelCashNotPending, (await apply.Handle(new ApplyHotelCashCommand(Tenant, id, Guid.NewGuid(), CashierShiftTests.Audit()), default)).Error);
    }

    [Theory]
    [InlineData("EURO", 10, "Finance.UnsupportedCurrency")]
    [InlineData("", 10, "Finance.UnsupportedCurrency")]
    [InlineData("JPY", 10, "Finance.UnsupportedCurrency")]
    [InlineData("TRY", -5, "Finance.InvalidAmount")]
    [InlineData("TRY", 0, "Finance.InvalidAmount")]
    [InlineData("TRY", 10.123, "Finance.InvalidAmount")]
    public async Task Malformed_events_become_rejected_records_never_poison_events(string currency, double amount, string error)
    {
        await Receipts(open: true).Handle(Received(Guid.NewGuid(), "Cash", (decimal)amount) with { Currency = currency }, default);
        await Refunds(open: true).Handle(Refunded(Guid.NewGuid(), "Cash", (decimal)amount) with { Currency = currency }, default);

        Assert.Equal(2, _movements.Items.Count);
        Assert.All(_movements.Items, m => Assert.Equal((HotelCashStatus.Rejected, error), (m.Status, m.ErrorCode)));
        Assert.Empty(_shift.Transactions);
    }

    [Fact]
    public async Task Overflowing_amount_is_rejected_with_a_storable_value()
    {
        await Receipts(open: true).Handle(Received(Guid.NewGuid(), "Cash", decimal.MaxValue), default);

        var rejected = Assert.Single(_movements.Items);
        Assert.Equal(HotelCashStatus.Rejected, rejected.Status);
        Assert.True(Math.Abs(rejected.Amount.Amount) < 1_000_000_000_000_000m);
    }

    [Fact]
    public async Task Foreign_currency_cash_is_recorded_in_the_received_currency()
    {
        await Receipts(open: true).Handle(Received(Guid.NewGuid(), "Cash", 100m) with { Currency = "EUR", FolioCurrency = "TRY", FolioAmount = 4_000m, Rate = 40m }, default);

        Assert.Equal(600m, _shift.Balance(Instrument.Cash, "EUR")); // açılış 500 + 100 EUR
    }

    private HotelPaymentReceivedCashConsumer Receipts(bool open) => new(new HotelCashRecorder(_movements, new Shifts(_shift, open), new Clock()), _inbox, _uow);

    private HotelPaymentRefundedCashConsumer Refunds(bool open) => new(new HotelCashRecorder(_movements, new Shifts(_shift, open), new Clock()), _inbox, _uow);

    private static HotelPaymentReceivedV1 Received(Guid paymentId, string method, decimal amount, bool deposit = false) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.NewGuid(), paymentId, method, "TRY", amount, deposit, "TRY", amount, 1m);

    private static HotelPaymentRefundedV1 Refunded(Guid reversalId, string method, decimal amount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.NewGuid(), Guid.NewGuid(), reversalId, method, "TRY", amount, "TRY", amount);

    private sealed class Movements : IHotelCashRepository
    {
        public List<HotelCashMovement> Items { get; } = [];

        public Task<HotelCashMovement?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(r => r.Id == id));

        public Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct) => Task.CompletedTask;

        public void Add(HotelCashMovement movement) => Items.Add(movement);

        public Task MarkApplied(HotelCashMovement original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
        {
            Items[Items.FindIndex(r => r.Id == original.Id)] = original with { Status = HotelCashStatus.Applied, ShiftId = shiftId, ResolvedAt = at };
            return Task.CompletedTask;
        }
    }

    private sealed class Shifts(CashierShift shift, bool open) : IShiftRepository
    {
        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult<CashierShift?>(shift.Id == shiftId ? shift : null);

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(open);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) =>
            Task.FromResult<TransactionLookup?>(null);

        public Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) => Task.FromResult<Guid?>(open ? shift.Id : null);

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
