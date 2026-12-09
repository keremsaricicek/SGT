using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.PromoCash;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Turnuva giriş ücreti/iade/ödül ve free play: giriş otomatik, çıkış farklı kasiyerle (dört göz), free play nakde dokunmaz, idempotent, bozuk olay Rejected.</summary>
public sealed class PromoCashTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;

    private readonly CashierShift _shift = CashierShiftTests.OpenShift();
    private readonly Movements _movements = new();
    private readonly Inbox _inbox = new();
    private readonly Uow _uow = new();

    [Fact]
    public void Drawer_operations_balance_and_cannot_be_reversed_or_overdrawn()
    {
        var fee = _shift.ReceiveTournamentEntryFee(Guid.NewGuid(), Money.Of(500m, "TRY"), CashierShiftTests.Audit(), Now).Value;
        var prizeId = Guid.NewGuid();
        var prize = _shift.PayTournamentPrize(prizeId, Money.Of(200m, "TRY"), CashierShiftTests.Audit(), Now).Value;

        Assert.Equal(10_300m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(0m, fee.Entries.Sum(e => e.Amount));
        Assert.Equal(0m, prize.Entries.Sum(e => e.Amount));
        Assert.Equal(FinanceErrors.CannotReversePromoCash, _shift.Reverse(prizeId, Guid.NewGuid(), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.InsufficientDrawer, _shift.PayTournamentPrize(Guid.NewGuid(), Money.Of(90_000m, "TRY"), CashierShiftTests.Audit(), Now).Error);
        Assert.Equal(FinanceErrors.NotShiftOwner, _shift.ReceiveTournamentEntryFee(Guid.NewGuid(), Money.Of(1m, "TRY"), CashierShiftTests.Audit(new UserId(Guid.NewGuid())), Now).Error);
    }

    [Fact]
    public async Task Entry_fee_with_an_open_shift_goes_to_the_drawer_once_even_if_redelivered()
    {
        var e = Fee(Guid.NewGuid(), 250m);

        await Fees(open: true).Handle(e, default);
        await Fees(open: true).Handle(e, default); // aynı olay: inbox
        await Fees(open: true).Handle(e with { EventId = Guid.NewGuid() }, default); // aynı kayıt, yeni olay kimliği: hareket kimliği

        Assert.Equal(10_250m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
        var m = Assert.Single(_movements.Items);
        Assert.Equal((PromoCashStatus.Applied, PromoCashKind.EntryFee, _shift.Id), (m.Status, m.Kind, m.ShiftId));
    }

    [Fact]
    public async Task Entry_fee_without_a_shift_stays_pending_and_the_cashier_applies_it_once()
    {
        await Fees(open: false).Handle(Fee(Guid.NewGuid(), 300m), default);
        var pending = Assert.Single(_movements.Items);
        Assert.Equal(PromoCashStatus.Pending, pending.Status);
        Assert.Empty(_shift.Transactions);

        var apply = Apply();
        var command = new ApplyPromoCashCommand(Tenant, pending.Id, _shift.Id, CashierShiftTests.Audit());
        Assert.True((await apply.Handle(command, default)).IsSuccess);
        Assert.True((await apply.Handle(command, default)).IsSuccess);

        Assert.Equal(10_300m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Single(_shift.Transactions);
        Assert.Equal(FinanceErrors.PromoCashNotFound, (await apply.Handle(command with { MovementId = Guid.NewGuid() }, default)).Error);
    }

    [Fact]
    public async Task Prize_is_never_auto_paid_and_only_a_different_cashier_can_apply_it()
    {
        var initiator = new UserId(Guid.NewGuid());
        await Prizes().Handle(Prize(Guid.NewGuid(), 1, 1_000m, CashierShiftTests.Audit(initiator)), default);
        var prize = Assert.Single(_movements.Items);
        Assert.Equal(PromoCashStatus.Pending, prize.Status);
        Assert.Equal(10_000m, _shift.Balance(Instrument.Cash, "TRY"));

        var apply = Apply();
        var sameUser = _movements.Items.Single() with { Audit = CashierShiftTests.Audit() }; // olayı başlatan = vardiya sahibi
        _movements.Items[0] = sameUser;
        Assert.Equal(FinanceErrors.PromoCashSameActor, (await apply.Handle(new ApplyPromoCashCommand(Tenant, prize.Id, _shift.Id, CashierShiftTests.Audit()), default)).Error);

        _movements.Items[0] = prize; // olayı başlatan başka kullanıcı
        Assert.True((await apply.Handle(new ApplyPromoCashCommand(Tenant, prize.Id, _shift.Id, CashierShiftTests.Audit()), default)).IsSuccess);
        Assert.Equal(9_000m, _shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FinanceErrors.PromoCashNotPending, (await apply.Handle(new ApplyPromoCashCommand(Tenant, prize.Id, Guid.NewGuid(), CashierShiftTests.Audit()), default)).Error);
    }

    [Fact]
    public async Task Apply_requires_the_actor_to_own_an_open_shift()
    {
        await Prizes().Handle(Prize(Guid.NewGuid(), 1, 100m, CashierShiftTests.Audit(new UserId(Guid.NewGuid()))), default);
        var id = _movements.Items.Single().Id;
        var stranger = CashierShiftTests.Audit(new UserId(Guid.NewGuid()));

        // Başkasının vardiyasına uygulama: vardiya sahibi değil.
        Assert.Equal(FinanceErrors.NotShiftOwner, (await Apply().Handle(new ApplyPromoCashCommand(Tenant, id, _shift.Id, stranger), default)).Error);
        Assert.Equal(PromoCashStatus.Pending, _movements.Items.Single().Status);

        // Kapalı vardiyaya uygulama.
        _shift.Close([new DrawerAmount(Instrument.Cash, "TRY", 10_000m), new DrawerAmount(Instrument.Chips, "TRY", 50_000m), new DrawerAmount(Instrument.Cash, "EUR", 500m)], null, CashierShiftTests.Audit(), Now);
        Assert.Equal(FinanceErrors.ShiftClosed, (await Apply().Handle(new ApplyPromoCashCommand(Tenant, id, _shift.Id, CashierShiftTests.Audit()), default)).Error);
        Assert.Equal(PromoCashStatus.Pending, _movements.Items.Single().Status);
    }

    [Fact]
    public async Task Prize_per_place_is_idempotent_and_a_short_drawer_keeps_it_pending()
    {
        var tournament = Guid.NewGuid();
        await Prizes().Handle(Prize(tournament, 1, 100m), default);
        await Prizes().Handle(Prize(tournament, 1, 100m), default);
        await Prizes().Handle(Prize(tournament, 2, 90_000m), default);

        Assert.Equal(2, _movements.Items.Count);
        var big = _movements.Items.Single(m => m.Amount.Amount == 90_000m);
        Assert.Equal(FinanceErrors.InsufficientDrawer, (await Apply().Handle(new ApplyPromoCashCommand(Tenant, big.Id, _shift.Id, CashierShiftTests.Audit()), default)).Error);
        Assert.Equal(PromoCashStatus.Pending, _movements.Items.Single(m => m.Id == big.Id).Status);
    }

    [Fact]
    public async Task Refund_needs_the_fee_to_be_in_the_drawer_first_and_cannot_exceed_it()
    {
        var registration = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Refunds().Handle(Refund(registration, 100m), default)); // ücret kaydı henüz yok: yeniden denenir

        await Fees(open: false).Handle(Fee(registration, 100m), default); // Pending
        await Refunds().Handle(Refund(registration, 100m), default);
        var refund = _movements.Items.Single(m => m.Kind == PromoCashKind.EntryFeeRefund);
        Assert.Equal(FinanceErrors.PromoCashFeeNotApplied, (await Apply().Handle(new ApplyPromoCashCommand(Tenant, refund.Id, _shift.Id, CashierShiftTests.Audit()), default)).Error);

        var feeId = _movements.Items.Single(m => m.Kind == PromoCashKind.EntryFee).Id;
        Assert.True((await Apply().Handle(new ApplyPromoCashCommand(Tenant, feeId, _shift.Id, CashierShiftTests.Audit()), default)).IsSuccess);
        Assert.True((await Apply().Handle(new ApplyPromoCashCommand(Tenant, refund.Id, _shift.Id, CashierShiftTests.Audit()), default)).IsSuccess);
        Assert.Equal(10_000m, _shift.Balance(Instrument.Cash, "TRY"));

        var other = Guid.NewGuid();
        await Fees(open: true).Handle(Fee(other, 50m), default);
        await Refunds().Handle(Refund(other, 80m), default); // ücretten fazla
        Assert.Equal((PromoCashStatus.Rejected, "Finance.InvalidAmount"), (_movements.Items.Last().Status, _movements.Items.Last().ErrorCode));
    }

    [Fact]
    public async Task Free_play_is_a_cost_record_only_and_never_touches_the_drawer()
    {
        var coupon = Guid.NewGuid();
        await FreePlays().Handle(Free(coupon, "EUR", 25m, 1_000m), default);
        await FreePlays().Handle(Free(coupon, "EUR", 25m, 1_000m), default);

        var m = Assert.Single(_movements.Items);
        Assert.Equal((PromoCashKind.FreePlay, PromoCashStatus.Applied, 1_000m, (Guid?)null), (m.Kind, m.Status, m.TryAmount, m.ShiftId));
        Assert.Empty(_shift.Transactions);
        Assert.Equal(500m, _shift.Balance(Instrument.Cash, "EUR"));
    }

    [Theory]
    [InlineData("EURO", 10, "Finance.UnsupportedCurrency")]
    [InlineData("JPY", 10, "Finance.UnsupportedCurrency")]
    [InlineData("TRY", -5, "Finance.InvalidAmount")]
    [InlineData("TRY", 0, "Finance.InvalidAmount")]
    [InlineData("TRY", 10.123, "Finance.InvalidAmount")]
    [InlineData("TRY", 10_000_000.01, "Finance.PromoCashAboveCeiling")]
    public async Task Malformed_or_oversized_events_become_rejected_records_never_poison_events(string currency, double amount, string error)
    {
        await Fees(open: true).Handle(Fee(Guid.NewGuid(), (decimal)amount) with { Currency = currency }, default);
        await Prizes().Handle(Prize(Guid.NewGuid(), 1, (decimal)amount) with { Currency = currency }, default);

        Assert.Equal(2, _movements.Items.Count);
        Assert.All(_movements.Items, m => Assert.Equal((PromoCashStatus.Rejected, error), (m.Status, m.ErrorCode)));
        Assert.Empty(_shift.Transactions);
    }

    [Fact]
    public async Task Overflowing_amount_is_rejected_with_a_storable_value()
    {
        await Prizes().Handle(Prize(Guid.NewGuid(), 1, decimal.MaxValue), default);

        var rejected = Assert.Single(_movements.Items);
        Assert.Equal(PromoCashStatus.Rejected, rejected.Status);
        Assert.Equal(0m, rejected.Amount.Amount);
    }

    [Fact]
    public async Task Free_play_without_a_positive_try_value_is_rejected()
    {
        await FreePlays().Handle(Free(Guid.NewGuid(), "TRY", 10m, 0m), default);
        Assert.Equal((PromoCashStatus.Rejected, "Finance.InvalidAmount"), (_movements.Items.Single().Status, _movements.Items.Single().ErrorCode));
    }

    private ApplyPromoCashHandler Apply() => new(_movements, new Shifts(_shift, open: true), _uow, new Clock());

    private PromoCashRecorder Recorder(bool open) => new(_movements, new Shifts(_shift, open), new Clock());

    private TournamentEntryFeeCollectedCashConsumer Fees(bool open) => new(Recorder(open), _inbox, _uow);

    private TournamentPrizeAwardedCashConsumer Prizes() => new(Recorder(open: true), _inbox, _uow);

    private TournamentEntryFeeRefundedCashConsumer Refunds() => new(Recorder(open: true), _movements, _inbox, _uow);

    private FreePlayRedeemedCostConsumer FreePlays() => new(Recorder(open: true), _inbox, _uow);

    private static TournamentEntryFeeCollectedV1 Fee(Guid registration, decimal amount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), Guid.NewGuid(), registration, Guid.NewGuid(), "TRY", amount);

    private static TournamentEntryFeeRefundedV1 Refund(Guid registration, decimal amount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(new UserId(Guid.NewGuid())), Guid.NewGuid(), registration, Guid.NewGuid(), "TRY", amount);

    private static TournamentPrizeAwardedV1 Prize(Guid tournament, int place, decimal amount, AuditContext? audit = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, audit ?? CashierShiftTests.Audit(new UserId(Guid.NewGuid())), tournament, place, Guid.NewGuid(), "TRY", amount);

    private static FreePlayRedeemedV1 Free(Guid coupon, string currency, decimal amount, decimal tryAmount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Now, Tenant, CashierShiftTests.Audit(), coupon, Guid.NewGuid(), Guid.NewGuid(), currency, amount, 40m, tryAmount);

    private sealed class Movements : IPromoCashRepository
    {
        public List<PromoCashMovement> Items { get; } = [];

        public Task<PromoCashMovement?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(r => r.Id == id));

        public Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct) => Task.CompletedTask;

        public void Add(PromoCashMovement movement) => Items.Add(movement);

        public Task MarkApplied(PromoCashMovement original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
        {
            Items[Items.FindIndex(r => r.Id == original.Id)] = original with { Status = PromoCashStatus.Applied, ShiftId = shiftId, ResolvedAt = at };
            return Task.CompletedTask;
        }
    }

    private sealed class Shifts(CashierShift shift, bool open) : IShiftRepository
    {
        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult<CashierShift?>(shift.Id == shiftId ? shift : null);

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(open);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) => Task.FromResult<TransactionLookup?>(null);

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
