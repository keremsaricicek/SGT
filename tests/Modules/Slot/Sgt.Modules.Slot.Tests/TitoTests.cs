using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Application.Tito;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

internal sealed class FakeTito : ITitoRepository
{
    public List<TitoTicket> Items { get; } = [];

    public Task<TitoTicket?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(t => t.TenantId == tenantId && t.Id == id));

    public Task<TitoTicket?> GetByValidation(TenantId tenantId, string v, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(t => t.TenantId == tenantId && t.ValidationNumber == v));

    public Task<IReadOnlyList<TitoTicket>> List(TenantId tenantId, TitoStatus? status, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TitoTicket>>(Items.Where(t => t.TenantId == tenantId && (status is null || t.Status == status)).Take(take).ToList());

    public Task<IReadOnlyList<TitoTicket>> ListDueForExpiry(TenantId tenantId, DateTimeOffset now, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TitoTicket>>(Items.Where(t => t.TenantId == tenantId && t.Status == TitoStatus.Issued && t.ExpiresAt <= now).Take(take).ToList());

    public Task<IReadOnlyList<TitoSummaryRow>> Summarize(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<TitoSummaryRow>>(Items.Where(t => t.TenantId == tenantId && t.IssuedAt >= from && t.IssuedAt < to)
            .GroupBy(t => (t.Amount.Currency, t.Status, Overdue: t.ExpiresAt <= now)).Select(g => new TitoSummaryRow(g.Key.Currency, g.Key.Status, g.Key.Overdue, g.Count(), g.Sum(t => t.Amount.Amount))).ToList());

    public void Add(TitoTicket ticket) => Items.Add(ticket);

    public void Update(TitoTicket ticket)
    {
    }
}

/// <summary>TITO bilet yaşam döngüsü (Spec 073).</summary>
public sealed class TitoTests
{
    private static readonly TenantId Tenant = SlotWorld.Tenant;
    private readonly SlotWorld _w = new();
    private readonly FakeTito _repo = new();
    private readonly FakeInbox _inbox = new();
    private int _seq;

    public TitoTests()
    {
        _w.AddMachine("SS-001");
    }

    private Task<Result<Guid>> Issue(Guid? id = null, string? number = null, decimal amount = 250.50m, string currency = "TRY", int days = 30, AuditContext? audit = null) =>
        new IssueTitoHandler(_repo, _w.Machines, _w.Outbox, _w.Uow, _w.Clock).Handle(
            new IssueTitoCommand(Tenant, id ?? Guid.NewGuid(), number ?? $"0000{++_seq:D10}", "ss-001", amount, currency, _w.Clock.UtcNow.AddMinutes(-1), days, audit ?? SlotWorld.Audit()), default);

    private Task<Result<Guid>> IssueAt(string asset, string number, decimal amount, string currency) =>
        new IssueTitoHandler(_repo, _w.Machines, _w.Outbox, _w.Uow, _w.Clock).Handle(
            new IssueTitoCommand(Tenant, Guid.NewGuid(), number, asset, amount, currency, _w.Clock.UtcNow.AddMinutes(-1), 30, SlotWorld.Audit()), default);

    private Task<Result<TitoRedemption>> Redeem(string number) =>
        new RedeemTitoHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(new RedeemTitoCommand(Tenant, number, SlotWorld.Audit()), default);

    [Fact]
    public async Task Issue_is_idempotent_by_id_and_rejects_changed_payload_or_taken_validation_number()
    {
        var id = Guid.NewGuid();
        Assert.True((await Issue(id, "000000000001")).IsSuccess);
        Assert.Equal(id, (await Issue(id, "000000000001")).Value);
        Assert.Single(_repo.Items);
        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await Issue(id, "000000000001", amount: 9m)).Error);
        Assert.Equal(SlotErrors.TitoValidationTaken, (await Issue(null, "000000000001")).Error);
    }

    [Theory]
    [InlineData("123", 10, "TRY", 30)]
    [InlineData("000000000001", 0, "TRY", 30)]
    [InlineData("000000000001", 10.123, "TRY", 30)]
    [InlineData("000000000001", 10, "JPY", 30)]
    [InlineData("000000000001", 10, "TRY", 0)]
    [InlineData("000000000001", 10, "TRY", 366)]
    public async Task Invalid_tickets_are_rejected(string number, decimal amount, string currency, int days)
    {
        Assert.Equal(SlotErrors.InvalidTitoTicket, (await Issue(null, number, amount, currency, days)).Error);
        Assert.Empty(_repo.Items);
    }

    [Fact]
    public async Task Redeem_requests_cash_once_and_expired_or_unknown_tickets_are_refused()
    {
        await Issue(null, "000000000001");
        await Issue(null, "000000000002", days: 1);

        var first = await Redeem("000000000001");
        var again = await Redeem("000000000001");

        Assert.Equal((250.50m, "TRY", false), (first.Value.Amount, first.Value.Currency, first.Value.NeedsApproval));
        Assert.Equal(first.Value.TicketId, again.Value.TicketId);
        Assert.Single(_w.Outbox.Events.OfType<TitoRedemptionRequestedV1>()); // tekrar istek ikinci ödeme açmaz
        Assert.Equal(TitoStatus.RedeemPending, _repo.Items[0].Status);
        Assert.Equal(SlotErrors.TitoNotFound, (await Redeem("999999999999")).Error);

        _w.Clock.UtcNow = _w.Clock.UtcNow.AddDays(2);
        Assert.Equal(SlotErrors.TitoExpired, (await Redeem("000000000002")).Error);
    }

    [Fact]
    public async Task Paid_event_marks_redeemed_idempotently_and_ignores_other_kinds()
    {
        await Issue(null, "000000000001");
        var ticket = _repo.Items.Single();
        await Redeem("000000000001");
        var consumer = new TitoPaidConsumer(_repo, _inbox, _w.Outbox, _w.Uow);
        StaffPayoutChangedV1 Event(string kind, Guid? eventId = null) => new(eventId ?? Guid.NewGuid(), Guid.NewGuid(), _w.Clock.UtcNow, Tenant, SlotWorld.Audit(), Guid.NewGuid(), kind, ticket.Id, "Applied", "TRY", 250.50m, "Cash", Guid.NewGuid(), null);

        await consumer.Handle(Event("Handpay"), default);
        Assert.Equal(TitoStatus.RedeemPending, ticket.Status);
        var paid = Event("Tito");
        await consumer.Handle(paid, default);
        await consumer.Handle(paid, default);

        Assert.Equal(TitoStatus.Redeemed, ticket.Status);
        Assert.NotNull(ticket.PaidAt);
        Assert.Equal(SlotErrors.TitoNotRedeemable, (await Redeem("000000000001")).Error);
    }

    [Fact]
    public async Task Machine_redeem_has_no_cash_event_and_blocks_a_second_use()
    {
        _w.AddMachine("SS-001");
        _w.AddMachine("SS-002");
        await Issue(null, "000000000001");
        var handler = new RedeemTitoAtMachineHandler(_repo, _w.Machines, _w.Outbox, _w.Uow, _w.Clock);

        Assert.True((await handler.Handle(new RedeemTitoAtMachineCommand(Tenant, "000000000001", "ss-002", SlotWorld.Audit()), default)).IsSuccess);
        Assert.True((await handler.Handle(new RedeemTitoAtMachineCommand(Tenant, "000000000001", "SS-002", SlotWorld.Audit()), default)).IsSuccess); // aynı makine: etkisiz
        Assert.Equal(SlotErrors.TitoNotRedeemable, (await handler.Handle(new RedeemTitoAtMachineCommand(Tenant, "000000000001", "SS-001", SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.MachineNotFound, (await handler.Handle(new RedeemTitoAtMachineCommand(Tenant, "000000000001", "NOPE", SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.TitoNotRedeemable, (await Redeem("000000000001")).Error);
        Assert.Empty(_w.Outbox.Events.OfType<TitoRedemptionRequestedV1>());
    }

    [Fact]
    public async Task Void_needs_a_second_person_blocks_redeem_while_pending_and_is_single_shot()
    {
        await Issue(null, "000000000001");
        var ticket = _repo.Items.Single();
        var requester = SlotWorld.Audit();
        var request = new RequestTitoVoidHandler(_repo, _w.Outbox, _w.Uow, _w.Clock);
        var decide = new DecideTitoVoidHandler(_repo, _w.Outbox, _w.Uow, _w.Clock);

        Assert.Equal(SlotErrors.TitoVoidNoteRequired, (await request.Handle(new RequestTitoVoidCommand(Tenant, ticket.Id, " ", requester), default)).Error);
        Assert.True((await request.Handle(new RequestTitoVoidCommand(Tenant, ticket.Id, "Makine hatası", requester), default)).IsSuccess);
        Assert.Equal(SlotErrors.TitoNotRedeemable, (await Redeem("000000000001")).Error);
        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideTitoVoidCommand(Tenant, ticket.Id, true, requester), default)).Error);

        Assert.True((await decide.Handle(new DecideTitoVoidCommand(Tenant, ticket.Id, false, SlotWorld.Audit()), default)).IsSuccess);
        Assert.Equal(TitoStatus.Issued, ticket.Status);
        Assert.Equal(SlotErrors.TitoNotVoidable, (await request.Handle(new RequestTitoVoidCommand(Tenant, ticket.Id, "Tekrar", requester), default)).Error); // tek sefer

        await Issue(null, "000000000002");
        var second = _repo.Items[1];
        await request.Handle(new RequestTitoVoidCommand(Tenant, second.Id, "Çift basım", requester), default);
        Assert.True((await decide.Handle(new DecideTitoVoidCommand(Tenant, second.Id, true, SlotWorld.Audit()), default)).IsSuccess);
        Assert.Equal(TitoStatus.Voided, second.Status);
        Assert.Equal(SlotErrors.TitoNotVoidable, (await decide.Handle(new DecideTitoVoidCommand(Tenant, second.Id, true, SlotWorld.Audit()), default)).Error);
    }

    [Fact]
    public async Task Expiry_is_deterministic_only_touches_due_issued_tickets_and_second_run_is_a_noop()
    {
        await Issue(null, "000000000001", days: 1);
        await Issue(null, "000000000002", days: 10);
        await Issue(null, "000000000003", days: 1);
        await Redeem("000000000003"); // ödeme bekleyen bilet süre dolumundan etkilenmez
        _w.Clock.UtcNow = _w.Clock.UtcNow.AddDays(2);
        var handler = new ExpireTitoHandler(_repo, _w.Outbox, _w.Uow, _w.Clock);

        var first = await handler.Handle(new ExpireTitoCommand(Tenant, SlotWorld.Audit()), default);
        var second = await handler.Handle(new ExpireTitoCommand(Tenant, SlotWorld.Audit()), default);

        Assert.Equal(new ExpireTitoReport(1, false), first.Value);
        Assert.Equal(new ExpireTitoReport(0, false), second.Value);
        Assert.Equal([TitoStatus.Expired, TitoStatus.Issued, TitoStatus.RedeemPending], _repo.Items.Select(t => t.Status));
    }

    [Fact]
    public async Task Reconciliation_balances_per_currency_across_all_states()
    {
        await Issue(null, "000000000001", 100m);
        await Issue(null, "000000000002", 200m);
        await Issue(null, "000000000003", 300m, days: 1);
        _w.Machines.Add(SlotMachine.Define(Guid.NewGuid(), Tenant, "SS-001-EUR", "Salon", "Demo", "M1", 0.01m, "EUR", 90m).Value);
        await IssueAt("SS-001-EUR", "000000000004", 50m, "EUR");
        await Redeem("000000000001");
        await new ExpireTitoHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(new ExpireTitoCommand(Tenant, SlotWorld.Audit()), default);
        _w.Clock.UtcNow = _w.Clock.UtcNow.AddDays(2); // 3 numaralı bilet gecikmiş (henüz expire edilmedi)
        var handler = new TitoReconciliationHandler(_repo, _w.Clock);

        var result = await handler.Handle(new TitoReconciliationQuery(Tenant, _w.Clock.UtcNow.AddDays(-10), _w.Clock.UtcNow.AddDays(1)), default);

        var try_ = result.Value.Single(l => l.Currency == "TRY");
        Assert.Equal((600m, 100m, 200m, 300m), (try_.Issued, try_.RedeemPending, try_.Outstanding, try_.Overdue));
        Assert.All(result.Value, l => Assert.True(l.Balanced));
        Assert.Equal(50m, result.Value.Single(l => l.Currency == "EUR").Outstanding);
        Assert.Equal(SlotErrors.InvalidRange, (await handler.Handle(new TitoReconciliationQuery(Tenant, _w.Clock.UtcNow, _w.Clock.UtcNow.AddDays(400)), default)).Error);
    }

    [Fact]
    public async Task Ticket_must_be_tied_to_a_registered_machine_with_the_same_currency_and_respect_the_amount_cap()
    {
        Assert.Equal(SlotErrors.TitoMachineMismatch, (await IssueAt("NOPE-1", "000000000001", 10m, "TRY")).Error);
        Assert.Equal(SlotErrors.TitoMachineMismatch, (await IssueAt("SS-001", "000000000001", 10m, "EUR")).Error); // makine TRY
        Assert.Equal(SlotErrors.InvalidTitoTicket, (await Issue(null, "000000000001", TitoTicket.MaxAmount + 0.01m)).Error);
        Assert.True((await Issue(null, "000000000001", TitoTicket.MaxAmount)).IsSuccess);
        Assert.Single(_repo.Items);
    }

    [Fact]
    public async Task The_person_who_issued_a_ticket_cannot_redeem_or_approve_it()
    {
        var issuer = SlotWorld.Audit();
        await Issue(null, "000000000001", 100m, audit: issuer);
        await Issue(null, "000000000002", 9_000m, audit: issuer);
        var redeemer = SlotWorld.Audit();

        Assert.Equal(SlotErrors.TitoSameActor, (await new RedeemTitoHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(new RedeemTitoCommand(Tenant, "000000000001", issuer), default)).Error);
        Assert.Empty(_w.Outbox.Events.OfType<TitoRedemptionRequestedV1>());

        await new RedeemTitoHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(new RedeemTitoCommand(Tenant, "000000000002", redeemer), default);
        var decide = new DecideTitoRedeemHandler(_repo, _w.Outbox, _w.Uow, _w.Clock);
        Assert.Equal(SlotErrors.TitoSameActor, (await decide.Handle(new DecideTitoRedeemCommand(Tenant, _repo.Items[1].Id, true, issuer), default)).Error);
    }

    [Fact]
    public async Task Ticket_above_the_threshold_needs_a_second_person_before_cash_payout_is_opened()
    {
        await Issue(null, "000000000001", TitoTicket.ApprovalThreshold, audit: SlotWorld.Audit()); // eşik dahil değil
        await Issue(null, "000000000002", TitoTicket.ApprovalThreshold + 0.01m, audit: SlotWorld.Audit());
        var requester = SlotWorld.Audit();
        var redeem = new RedeemTitoHandler(_repo, _w.Outbox, _w.Uow, _w.Clock);
        var decide = new DecideTitoRedeemHandler(_repo, _w.Outbox, _w.Uow, _w.Clock);
        var big = _repo.Items[1];

        Assert.False((await redeem.Handle(new RedeemTitoCommand(Tenant, "000000000001", requester), default)).Value.NeedsApproval);
        Assert.Single(_w.Outbox.Events.OfType<TitoRedemptionRequestedV1>());

        Assert.True((await redeem.Handle(new RedeemTitoCommand(Tenant, "000000000002", requester), default)).Value.NeedsApproval);
        Assert.True((await redeem.Handle(new RedeemTitoCommand(Tenant, "000000000002", requester), default)).Value.NeedsApproval); // tekrar etkisiz
        Assert.Equal(TitoStatus.RedeemApproval, big.Status);
        Assert.Single(_w.Outbox.Events.OfType<TitoRedemptionRequestedV1>()); // onaya kadar ödeme açılmadı

        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideTitoRedeemCommand(Tenant, big.Id, true, requester), default)).Error);
        Assert.True((await decide.Handle(new DecideTitoRedeemCommand(Tenant, big.Id, false, SlotWorld.Audit()), default)).IsSuccess); // red: Issued'a döner
        Assert.Equal(TitoStatus.Issued, big.Status);
        await redeem.Handle(new RedeemTitoCommand(Tenant, "000000000002", requester), default);
        Assert.True((await decide.Handle(new DecideTitoRedeemCommand(Tenant, big.Id, true, SlotWorld.Audit()), default)).IsSuccess);

        Assert.Equal(TitoStatus.RedeemPending, big.Status);
        Assert.Equal(2, _w.Outbox.Events.OfType<TitoRedemptionRequestedV1>().Count());
        Assert.Equal(SlotErrors.TitoNotRedeemable, (await decide.Handle(new DecideTitoRedeemCommand(Tenant, big.Id, true, SlotWorld.Audit()), default)).Error);
    }
}
