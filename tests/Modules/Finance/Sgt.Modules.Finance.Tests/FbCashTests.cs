using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.FbCash;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.FoodBeverage.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 033 KK3: F&amp;B nakit tahsilatı açık vardiya + çekmeceye yazılır; vardiya yoksa bekler; tekrar işlenmez; kayıp yok.</summary>
public sealed class FbCashTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;

    private readonly CashierShift _shift = CashierShiftTests.OpenShift();
    private readonly Receipts _receipts = new();
    private readonly Shifts _shifts;
    private readonly Inbox _inbox = new();
    private readonly Uow _uow = new();

    public FbCashTests() => _shifts = new Shifts(_shift);

    [Fact]
    public void Receive_adds_cash_to_the_drawer_balanced_against_fb_sales_and_cannot_be_reversed()
    {
        var id = Guid.NewGuid();

        var tx = _shift.ReceiveFbCash(id, Money.Of(250m, "TRY"), CashierShiftTests.Audit(), Now).Value;

        Assert.Equal(10_250m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(0m, tx.Entries.Sum(e => e.Amount));
        Assert.Equal(CageTransactionType.FbCashReceipt, tx.Type);
        Assert.Equal(FinanceErrors.CannotReverseFbReceipt, _shift.Reverse(id, Guid.NewGuid(), CashierShiftTests.Audit(), Now).Error);
    }

    [Fact]
    public void Receive_rejects_foreign_user_unsupported_currency_and_bad_amount()
    {
        var other = CashierShiftTests.Audit(new UserId(Guid.NewGuid()));

        Assert.Equal(FinanceErrors.NotShiftOwner, _shift.ReceiveFbCash(Guid.NewGuid(), Money.Of(10m, "TRY"), other, Now).Error);
        Assert.Equal(FinanceErrors.UnsupportedCurrency, _shift.ReceiveFbCash(Guid.NewGuid(), Money.Of(10m, "JPY"), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.InvalidAmount, _shift.ReceiveFbCash(Guid.NewGuid(), Money.Of(10.123m, "TRY"), CashierShiftTests.Audit(), Now).Error);
    }

    [Fact]
    public async Task Event_with_open_shift_is_applied_once_and_replays_are_harmless()
    {
        var e = Event(100m, "TRY");

        await Consumer().Handle(e, default);
        await Consumer().Handle(e, default); // aynı olay: inbox
        await Consumer().Handle(e with { EventId = Guid.NewGuid() }, default); // aynı ödeme, yeni olay kimliği: kayıt anahtarı

        var receipt = Assert.Single(_receipts.Items);
        Assert.Equal((FbCashReceiptStatus.Applied, _shift.Id), (receipt.Status, receipt.ShiftId));
        Assert.Equal(10_100m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
    }

    [Fact]
    public async Task Event_without_open_shift_is_kept_pending_visible_and_later_applied_once()
    {
        _shifts.HasOpen = false;
        var e = Event(75m, "EUR");

        await Consumer().Handle(e, default);

        var pending = Assert.Single(_receipts.Items);
        Assert.Equal(FbCashReceiptStatus.Pending, pending.Status);
        Assert.Empty(_shift.Transactions);

        var apply = new ApplyFbCashHandler(_receipts, _shifts, _uow, new Clock());
        var command = new ApplyFbCashCommand(Tenant, e.PaymentId, _shift.Id, CashierShiftTests.Audit());
        Assert.True((await apply.Handle(command, default)).IsSuccess);
        Assert.True((await apply.Handle(command, default)).IsSuccess); // tekrar: aynı sonuç, ikinci nakit girişi yok

        Assert.Equal(FbCashReceiptStatus.Applied, _receipts.Items.Single().Status);
        Assert.Equal(575m, _shift.Balance(Instrument.Cash, "EUR"));
        Assert.Single(_shift.Transactions);
    }

    [Fact]
    public async Task Unsupported_currency_is_recorded_as_rejected_not_lost_or_thrown()
    {
        await Consumer().Handle(Event(10m, "JPY"), default);

        var rejected = Assert.Single(_receipts.Items);
        Assert.Equal((FbCashReceiptStatus.Rejected, "Finance.UnsupportedCurrency"), (rejected.Status, rejected.ErrorCode));
        Assert.Empty(_shift.Transactions);
    }

    [Theory]
    [InlineData("EURO", 10, "Finance.UnsupportedCurrency", true)]
    [InlineData("", 10, "Finance.UnsupportedCurrency", true)]
    [InlineData("JPY", 10, "Finance.UnsupportedCurrency", false)]
    [InlineData("TRY", -5, "Finance.InvalidAmount", true)]
    [InlineData("TRY", 0, "Finance.InvalidAmount", false)]
    [InlineData("TRY", 10.123, "Finance.InvalidAmount", true)]
    public async Task Malformed_event_is_recorded_as_rejected_never_thrown_or_left_pending(string currency, double amount, string error, bool hasOpenShift)
    {
        _shifts.HasOpen = hasOpenShift;
        var e = Event((decimal)amount, currency);

        await Consumer().Handle(e, default); // fırlatmamalı (poison olay yok)
        await Consumer().Handle(e with { EventId = Guid.NewGuid() }, default);

        var rejected = Assert.Single(_receipts.Items);
        Assert.Equal((FbCashReceiptStatus.Rejected, error), (rejected.Status, rejected.ErrorCode));
        Assert.Empty(_shift.Transactions);
    }

    [Fact]
    public async Task Overflowing_amount_is_rejected_with_a_storable_value()
    {
        await Consumer().Handle(Event(decimal.MaxValue, "TRY"), default);

        var rejected = Assert.Single(_receipts.Items);
        Assert.Equal(FbCashReceiptStatus.Rejected, rejected.Status);
        Assert.True(Math.Abs(rejected.Amount.Amount) < 1_000_000_000_000_000m);
    }

    [Fact]
    public async Task Apply_unknown_or_already_rejected_or_foreign_shift_is_refused()
    {
        var apply = new ApplyFbCashHandler(_receipts, _shifts, _uow, new Clock());
        Assert.Equal(FinanceErrors.FbCashNotFound, (await apply.Handle(new ApplyFbCashCommand(Tenant, Guid.NewGuid(), _shift.Id, CashierShiftTests.Audit()), default)).Error);

        var rejected = Event(10m, "JPY");
        await Consumer().Handle(rejected, default);
        Assert.Equal(FinanceErrors.FbCashNotPending, (await apply.Handle(new ApplyFbCashCommand(Tenant, rejected.PaymentId, _shift.Id, CashierShiftTests.Audit()), default)).Error);

        _shifts.HasOpen = false;
        var pending = Event(10m, "TRY");
        await Consumer().Handle(pending, default);
        var stranger = CashierShiftTests.Audit(new UserId(Guid.NewGuid()));
        Assert.Equal(FinanceErrors.NotShiftOwner, (await apply.Handle(new ApplyFbCashCommand(Tenant, pending.PaymentId, _shift.Id, stranger), default)).Error);
        Assert.Equal(FbCashReceiptStatus.Pending, _receipts.Items.Single(r => r.PaymentId == pending.PaymentId).Status);
    }

    private FbCashReceivedConsumer Consumer() => new(_receipts, _shifts, _inbox, _uow, new Clock());

    private static FbCashReceivedV1 Event(decimal amount, string currency) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.NewGuid(), Guid.NewGuid(), currency, amount);

    private sealed class Receipts : IFbCashReceiptRepository
    {
        public List<FbCashReceipt> Items { get; } = [];

        public Task<FbCashReceipt?> Get(TenantId tenantId, Guid paymentId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(r => r.PaymentId == paymentId));

        public Task LockForApply(TenantId tenantId, Guid paymentId, CancellationToken ct) => Task.CompletedTask;

        public void Add(FbCashReceipt receipt) => Items.Add(receipt);

        public Task MarkApplied(FbCashReceipt original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
        {
            Items[Items.FindIndex(r => r.PaymentId == original.PaymentId)] = original with { Status = FbCashReceiptStatus.Applied, ShiftId = shiftId, ResolvedAt = at };
            return Task.CompletedTask;
        }
    }

    private sealed class Shifts(CashierShift shift) : IShiftRepository
    {
        public bool HasOpen { get; set; } = true;

        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult<CashierShift?>(shift.Id == shiftId ? shift : null);

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(HasOpen);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) =>
            Task.FromResult(shift.FindTransaction(transactionId) is { } t ? new TransactionLookup(shift.Id, t) : null);

        public Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) => Task.FromResult<Guid?>(HasOpen ? shift.Id : null);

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
