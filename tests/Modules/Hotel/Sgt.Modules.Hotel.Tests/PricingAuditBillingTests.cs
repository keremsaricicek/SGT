using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Billing;
using Sgt.Modules.Hotel.Application.CityLedger;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Setup;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 059–063: fiyat planı, gece denetimi, fatura numarası, folio bölme/aktarım, cari hesap, tanım düzenleme; bellek içi sahtelerle.</summary>
public sealed class PricingAuditBillingTests
{
    private readonly FakeRoomTypes _types = new();
    private readonly FakeRooms _rooms = new();
    private readonly FakeReservations _reservations = new();
    private readonly FakeFolios _folios = new();
    private readonly FakeGuests _guests = new();
    private readonly FakeRatePlans _plans = new();
    private readonly FakeNightAudits _audits = new();
    private readonly FakeInvoices _invoices = new();
    private readonly FakeCityLedger _ledger = new();
    private readonly FakeTax _tax = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private FolioAccess Access() => new(_folios, _clock);

    private RoomType NewType(string code = "STD", decimal rate = 100m)
    {
        var type = RoomType.Define(Guid.NewGuid(), T.Tenant, code, "Standart", 2, "EUR", rate, 10m, T.Audit(), T.Now).Value;
        _types.Add(type);
        return type;
    }

    private async Task<Guid> Plan(RoomType type, decimal baseRate = 100m, int minNights = 1)
    {
        var id = Guid.NewGuid();
        var r = await new DefineRatePlanHandler(_plans, _types, _clock, _uow).Handle(new DefineRatePlanCommand(T.Tenant, id, type.Id, $"P{_plans.Items.Count}", "Plan", baseRate, minNights, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : string.Empty);
        return id;
    }

    private Task<Result<Guid>> Season(Guid plan, int fromOffset, int toOffset, decimal rate, int min = 1, bool cta = false, bool ctd = false, Guid? id = null) =>
        new AddRateSeasonHandler(_plans, _clock, _uow).Handle(
            new AddRateSeasonCommand(T.Tenant, plan, id ?? Guid.NewGuid(), T.Today.AddDays(fromOffset), T.Today.AddDays(toOffset), rate, min, cta, ctd, T.Audit()), default);

    private Task<Result<Guid>> Reserve(RoomType type, int fromOffset, int nights, Guid? plan = null, Guid? id = null, Guid? guest = null) =>
        new CreateReservationHandler(_reservations, _types, _guests, new AvailabilityGuard(_rooms, _reservations), new StayPricer(_plans), _clock, _uow).Handle(
            new CreateReservationCommand(T.Tenant, id ?? Guid.NewGuid(), type.Id, T.Today.AddDays(fromOffset), T.Today.AddDays(fromOffset + nights), 1, guest, T.Audit(), plan), default);

    private void AddRooms(RoomType type, int n)
    {
        for (var i = 0; i < n; i++)
        {
            _rooms.Add(Room.Restore(Guid.NewGuid(), T.Tenant, $"9{_rooms.Items.Count}", 1, type.Id, HousekeepingStatus.Clean, null));
        }
    }

    private (Reservation Stay, Room Room) CheckedIn(RoomType type, int arrivalOffset = 0, int nights = 3, Guid? planId = null)
    {
        var room = Room.Restore(Guid.NewGuid(), T.Tenant, $"{_rooms.Items.Count + 100}", 1, type.Id, HousekeepingStatus.Clean, null);
        _rooms.Add(room);
        var guest = Guest.Restore(Guid.NewGuid(), T.Tenant, "A", "B", "TR", null, GuestDocumentType.Passport, $"X{_guests.Items.Count}", null, null);
        _guests.Add(guest);
        var arrival = T.Today.AddDays(arrivalOffset);
        var quote = planId is { } p ? _plans.Items[p].Quote(type.Id, arrival, arrival.AddDays(nights)).Value : null;
        var r = Reservation.Request(Guid.NewGuid(), T.Tenant, type, arrival, arrival.AddDays(nights), 1, ReservationSource.FrontDesk, guest.Id, null, arrival, T.Audit(), T.Now, quote).Value;
        Assert.True(r.CheckIn(room, false, arrival, T.Audit(), T.Now).IsSuccess);
        _reservations.Add(r);
        return (r, room);
    }

    private Task<Result<NightAuditView>> Audit(int dayOffset) =>
        new RunNightAuditHandler(_reservations, Access(), _audits, _clock, _uow).Handle(new RunNightAuditCommand(T.Tenant, T.Today.AddDays(dayOffset), T.Audit()), default);

    // ---- Spec 059 fiyat planı ----

    [Fact]
    public async Task Season_prices_each_night_and_base_rate_fills_gaps()
    {
        var type = NewType();
        var plan = await Plan(type, 100m);
        Assert.True((await Season(plan, 1, 3, 150m)).IsSuccess); // gece +1 ve +2
        var quote = _plans.Items[plan].Quote(type.Id, T.Today, T.Today.AddDays(4)).Value;
        Assert.Equal([100m, 150m, 150m, 100m], quote.Nights.Select(n => n.Amount));
        Assert.Equal(500m, quote.Total);
        Assert.Equal("EUR", quote.Currency);
    }

    [Fact]
    public async Task Restrictions_min_nights_cta_ctd_and_overlap_are_enforced()
    {
        var type = NewType();
        var plan = await Plan(type, 100m, minNights: 2);
        Assert.True((await Season(plan, 10, 20, 200m, min: 3, cta: true)).IsSuccess);
        Assert.True((await Season(plan, 30, 40, 200m, ctd: true)).IsSuccess);
        Assert.Equal(HotelErrors.SeasonOverlap, (await Season(plan, 15, 25, 99m)).Error);
        Assert.Equal(HotelErrors.InvalidRange, (await Season(plan, 5, 5, 99m)).Error);
        Assert.Equal(HotelErrors.InvalidAmount, (await Season(plan, 50, 60, 0m)).Error);
        var p = _plans.Items[plan];
        Assert.Equal(HotelErrors.MinNightsNotMet, p.Quote(type.Id, T.Today, T.Today.AddDays(1)).Error); // plan asgarisi 2
        Assert.Equal(HotelErrors.ClosedToArrival, p.Quote(type.Id, T.Today.AddDays(12), T.Today.AddDays(16)).Error);
        Assert.Equal(HotelErrors.ClosedToDeparture, p.Quote(type.Id, T.Today.AddDays(28), T.Today.AddDays(31)).Error);
        Assert.True(p.Quote(type.Id, T.Today.AddDays(27), T.Today.AddDays(29)).IsSuccess);
    }

    [Fact]
    public async Task Reservation_total_comes_from_the_plan_and_is_a_snapshot()
    {
        var type = NewType();
        var plan = await Plan(type, 100m);
        await Season(plan, 1, 3, 150m);
        var id = Guid.NewGuid();
        AddRooms(type, 3);
        var made = await Reserve(type, 0, 3, plan, id);
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Code : "");
        var r = _reservations.Items[id];
        Assert.Equal(400m, r.TotalAmount);
        Assert.Equal(plan, r.RatePlanId);
        Assert.Equal(150m, r.RateForNight(T.Today.AddDays(1)));
        Assert.Equal(100m, r.NightlyRate.Amount);

        // plan sonradan değişse de rezervasyon fiyatı sabittir; aynı anahtar aynı sonucu döner
        await Season(plan, 3, 6, 999m);
        Assert.Equal(400m, r.TotalAmount);
        Assert.Equal(id, (await Reserve(type, 0, 3, plan, id)).Value);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Reserve(type, 0, 3, null, id)).Error);

        // oda ücreti geceleri plan fiyatıyla yazılır
        var (stay, _) = CheckedIn(type, 0, 3, plan);
        var folio = await Access().GetOrOpen(T.Tenant, stay, T.Audit(), default);
        Assert.Equal(3, NightPoster.Post(folio, stay, T.Today.AddDays(5), T.Audit(), T.Now).Value);
        Assert.Equal([100m, 150m, 150m], folio.Entries.OrderBy(e => e.NightDate).Select(e => e.Amount.Amount));
        Assert.Equal(400m, folio.DebitTotal);
    }

    [Fact]
    public async Task Plan_must_match_room_type_be_active_and_restrictions_block_reservation()
    {
        var type = NewType("A");
        var other = NewType("B");
        var plan = await Plan(type, 100m);
        await Season(plan, 0, 5, 100m, cta: true);
        Assert.Equal(HotelErrors.ClosedToArrival, (await Reserve(type, 1, 2, plan)).Error);
        Assert.Equal(HotelErrors.RatePlanMismatch, (await Reserve(other, 8, 2, plan)).Error);
        Assert.Equal(HotelErrors.RatePlanNotFound, (await Reserve(type, 8, 2, Guid.NewGuid())).Error);
        await new SetRatePlanActiveHandler(_plans, _clock, _uow).Handle(new SetRatePlanActiveCommand(T.Tenant, plan, false, T.Audit()), default);
        Assert.Equal(HotelErrors.RatePlanInactive, (await Reserve(type, 8, 2, plan)).Error);
        Assert.Empty(_reservations.Items);
        Assert.Equal(HotelErrors.CodeTaken, (await new DefineRatePlanHandler(_plans, _types, _clock, _uow).Handle(
            new DefineRatePlanCommand(T.Tenant, Guid.NewGuid(), type.Id, _plans.Items[plan].Code, "x", 10m, 1, T.Audit()), default)).Error);
    }

    // ---- Spec 060 gece denetimi ----

    [Fact]
    public async Task Night_audit_posts_room_charges_marks_no_shows_and_is_idempotent()
    {
        var type = NewType();
        var (stay, _) = CheckedIn(type, 0, 3);
        AddRooms(type, 2);
        var noShowId = (await Reserve(type, 0, 2)).Value; // bugün giriş, hiç gelmedi
        var future = (await Reserve(type, 5, 2)).Value;

        var first = await Audit(0);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : string.Empty);
        Assert.Equal((1, 1, 1, false), (first.Value.StaysProcessed, first.Value.NightsPosted, first.Value.NoShows, first.Value.AlreadyClosed));
        Assert.Equal(ReservationStatus.NoShow, _reservations.Items[noShowId].Status);
        Assert.Equal(ReservationStatus.Approved, _reservations.Items[future].Status);
        Assert.Single(_folios.Items[stay.Id].Entries);

        // aynı gün tekrar: kayıt aynen döner, yeni kalem yok
        var again = await Audit(0);
        Assert.True(again.Value.AlreadyClosed);
        Assert.Equal(1, again.Value.NightsPosted);
        Assert.Single(_folios.Items[stay.Id].Entries);
        Assert.Equal(100m, _folios.Items[stay.Id].DebitTotal);

        // ertesi gün: ikinci gece
        _clock.UtcNow = T.Now.AddDays(1);
        var next = await Audit(1);
        Assert.Equal(1, next.Value.NightsPosted);
        Assert.Equal(2, _folios.Items[stay.Id].Entries.Count);
    }

    [Fact]
    public async Task Night_audit_runs_in_sequence_and_not_for_the_future()
    {
        var type = NewType();
        CheckedIn(type, 0, 5);
        Assert.Equal(HotelErrors.AuditDateInFuture, (await Audit(1)).Error);
        _clock.UtcNow = T.Now.AddDays(4);
        Assert.True((await Audit(0)).IsSuccess);
        Assert.Equal(HotelErrors.AuditOutOfSequence, (await Audit(2)).Error);
        Assert.True((await Audit(1)).IsSuccess);
        Assert.True((await Audit(2)).IsSuccess);
        Assert.All(_folios.Items.Values, f => Assert.Equal(f.Entries.Count, f.Entries.Select(e => e.NightDate).Distinct().Count()));
    }

    [Fact]
    public async Task Night_audit_processes_in_batches_and_relocks_each_batch()
    {
        var type = NewType();
        for (var i = 0; i < RunNightAuditHandler.BatchSize + 5; i++)
        {
            CheckedIn(type, 0, 2);
        }

        var run = await Audit(0);
        Assert.Equal(RunNightAuditHandler.BatchSize + 5, run.Value.StaysProcessed);
        Assert.Equal(RunNightAuditHandler.BatchSize + 5, run.Value.NightsPosted);
        Assert.True(_audits.Locks >= 4);
        Assert.True(_uow.Commits >= 3);
    }

    // ---- Spec 061 fatura ----

    private async Task<Guid> ClosedStay(RoomType type, int nights = 2, decimal? spa = null)
    {
        var (stay, room) = CheckedIn(type, 0, nights);
        _clock.UtcNow = T.Now.AddDays(nights);
        var folio = await Access().GetOrOpen(T.Tenant, stay, T.Audit(), default);
        NightPoster.Post(folio, stay, T.Today.AddDays(nights), T.Audit(), _clock.UtcNow);
        if (spa is { } amount)
        {
            Assert.True(folio.PostCharge(Guid.NewGuid(), FolioEntryKind.Spa, Money.Of(amount, "EUR"), 10m, "Masaj", null, null, null, null, T.Audit(), _clock.UtcNow).IsSuccess);
        }

        Assert.True(folio.TakePayment(Guid.NewGuid(), FolioEntryKind.Cash, Money.Of(folio.Balance, "EUR"), false, null, null, null, T.Audit(), _clock.UtcNow).IsSuccess);
        Assert.True(await new CheckOutHandler(_reservations, _rooms, Access(), _clock, _uow).Handle(new CheckOutCommand(T.Tenant, stay.Id, T.Audit()), default) is { IsSuccess: true });
        _ = room;
        return stay.Id;
    }

    private Task<Result<IssuedInvoice>> Invoice(Guid folio, string name = "Acme Ltd", Guid? id = null, string? tax = "123") =>
        new IssueInvoiceHandler(_folios, _invoices, _invoices, _clock, _uow).Handle(new IssueInvoiceCommand(T.Tenant, id ?? Guid.NewGuid(), folio, name, tax, T.Audit()), default);

    [Fact]
    public async Task Invoice_numbers_are_sequential_without_gaps_and_failures_consume_nothing()
    {
        var type = NewType();
        var a = await ClosedStay(type, 2, spa: 50m);
        var b = await ClosedStay(type, 1);
        var open = CheckedIn(type, 0, 2).Stay;
        await Access().GetOrOpen(T.Tenant, open, T.Audit(), default);

        Assert.Equal(HotelErrors.FolioNotClosed, (await Invoice(open.Id)).Error);
        Assert.Equal(HotelErrors.InvoiceInvalid, (await Invoice(a, " ")).Error);
        Assert.Equal(HotelErrors.FolioNotFound, (await Invoice(Guid.NewGuid())).Error);

        var id = Guid.NewGuid();
        var first = await Invoice(a, id: id);
        Assert.Equal("FAT-2026-000001", first.Value.Number);
        var invoice = _invoices.Items[id];
        Assert.Equal(250m, invoice.Gross); // 2 gece + masaj
        Assert.Equal(HotelRules.TaxOf(200m, 10m) + HotelRules.TaxOf(50m, 10m), invoice.Tax);
        Assert.Equal(invoice.Gross, invoice.Lines.Sum(l => l.Gross));

        // tekrar: aynı numara; farklı içerik: çakışma; aynı folioya ikinci fatura: reddedilir
        Assert.Equal("FAT-2026-000001", (await Invoice(a, id: id)).Value.Number);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Invoice(a, "Başka", id: id)).Error);
        Assert.Equal(HotelErrors.InvoiceExists, (await Invoice(a)).Error);
        Assert.Equal("FAT-2026-000002", (await Invoice(b)).Value.Number);
    }

    [Fact]
    public async Task Receipt_is_issued_per_cash_payment_once_with_its_own_series()
    {
        var type = NewType();
        var stay = await ClosedStay(type, 1);
        var payment = _folios.Items[stay].Entries.Single(e => e.Kind == FolioEntryKind.Cash);
        var handler = new IssueReceiptHandler(_folios, _invoices, _invoices, _clock, _uow);
        var id = Guid.NewGuid();
        var r = await handler.Handle(new IssueReceiptCommand(T.Tenant, id, stay, payment.Id, null, T.Audit()), default);
        Assert.Equal("MAK-2026-000001", r.Value.Number);
        Assert.Equal(100m, _invoices.Items[id].Gross);
        Assert.Equal(HotelErrors.InvoiceExists, (await handler.Handle(new IssueReceiptCommand(T.Tenant, Guid.NewGuid(), stay, payment.Id, null, T.Audit()), default)).Error);
        var charge = _folios.Items[stay].Entries.First(e => e.IsCharge);
        Assert.Equal(HotelErrors.ReceiptEntryInvalid, (await handler.Handle(new IssueReceiptCommand(T.Tenant, Guid.NewGuid(), stay, charge.Id, null, T.Audit()), default)).Error);
        Assert.Equal("FAT-2026-000001", (await Invoice(stay)).Value.Number); // seri bağımsız
    }

    // ---- Spec 062 folio bölme, aktarım, cari hesap ----

    private async Task<(Reservation Stay, Folio Main)> Stay(RoomType type)
    {
        var (stay, _) = CheckedIn(type, 0, 3);
        var main = await Access().GetOrOpen(T.Tenant, stay, T.Audit(), default);
        NightPoster.Post(main, stay, T.Today.AddDays(2), T.Audit(), T.Now);
        return (stay, main);
    }

    private Task<Result<Guid>> Split(Guid res, string label = "Şirket", Guid? id = null) =>
        new OpenSplitFolioHandler(_reservations, Access(), _folios, _clock, _uow).Handle(new OpenSplitFolioCommand(T.Tenant, res, id ?? Guid.NewGuid(), label, T.Audit()), default);

    private Task<Result> Transfer(Guid from, Guid entry, Guid to, Guid? id = null) =>
        new TransferChargeHandler(_folios, _clock, _uow).Handle(new TransferChargeCommand(T.Tenant, from, entry, to, id ?? Guid.NewGuid(), T.Audit()), default);

    [Fact]
    public async Task Split_folio_and_transfer_move_the_charge_once_and_keep_totals()
    {
        var type = NewType();
        var (stay, main) = await Stay(type);
        var splitId = (await Split(stay.Id)).Value;
        var split = _folios.Items[splitId];
        Assert.Equal((stay.Id, 2, "Şirket"), (split.ReservationId, split.Window, split.Label));
        Assert.Equal(splitId, (await Split(stay.Id, id: splitId)).Value);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Split(stay.Id, "Başka", splitId)).Error);
        Assert.Equal(HotelErrors.FolioLabelInvalid, (await Split(stay.Id, " ")).Error);
        Assert.True((await Split(stay.Id)).IsSuccess);
        Assert.True((await Split(stay.Id)).IsSuccess);
        Assert.Equal(HotelErrors.TooManyFolios, (await Split(stay.Id)).Error);

        var night = main.Entries.First(e => e.Kind == FolioEntryKind.RoomCharge);
        var transferId = Guid.NewGuid();
        Assert.True((await Transfer(main.Id, night.Id, splitId, transferId)).IsSuccess);
        Assert.True((await Transfer(main.Id, night.Id, splitId, transferId)).IsSuccess); // idempotent
        Assert.Equal(200m, main.Balance); // 300 - 100
        Assert.Equal(100m, split.Balance);
        Assert.Equal(night.Id, split.Entries.Single().TransferredFromEntryId);
        Assert.Equal(night.TaxRatePercent, split.Entries.Single().TaxRatePercent);
        Assert.Equal(HotelErrors.TransferNotAllowed, (await Transfer(main.Id, night.Id, splitId)).Error); // zaten aktarılmış
        Assert.Equal(HotelErrors.TransferTargetInvalid, (await Transfer(main.Id, main.Entries[^1].Id, main.Id)).Error);
        Assert.Equal(HotelErrors.FolioNotFound, (await Transfer(main.Id, main.Entries[^1].Id, Guid.NewGuid())).Error);
        // aktarılan kalem düzeltilemez (karşı satırı var); aktarım çıkış satırı da düzeltilemez
        Assert.Equal(HotelErrors.EntryNotReversible, main.RequestReversal(Guid.NewGuid(), night.Id, "x", T.Audit(), T.Now).Error);
    }

    [Fact]
    public async Task Checkout_closes_every_split_and_needs_each_one_settled()
    {
        var type = NewType();
        var (stay, main) = await Stay(type);
        var splitId = (await Split(stay.Id)).Value;
        await Transfer(main.Id, main.Entries[0].Id, splitId);
        Assert.True(main.TakePayment(Guid.NewGuid(), FolioEntryKind.Cash, Money.Of(main.Balance, "EUR"), false, null, null, null, T.Audit(), T.Now).IsSuccess);
        _clock.UtcNow = T.Now.AddDays(3);
        var checkout = new CheckOutHandler(_reservations, _rooms, Access(), _clock, _uow);
        Assert.Equal(HotelErrors.FolioNotSettled, (await checkout.Handle(new CheckOutCommand(T.Tenant, stay.Id, T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Checkout_succeeds_when_splits_are_settled_and_closes_them()
    {
        var type = NewType();
        var (stay, main) = await Stay(type);
        var splitId = (await Split(stay.Id)).Value;
        await Transfer(main.Id, main.Entries[0].Id, splitId);
        Assert.True(main.TakePayment(Guid.NewGuid(), FolioEntryKind.Cash, Money.Of(main.Balance, "EUR"), false, null, null, null, T.Audit(), T.Now).IsSuccess);
        Assert.True(_folios.Items[splitId].TakePayment(Guid.NewGuid(), FolioEntryKind.Card, Money.Of(100m, "EUR"), false, null, null, null, T.Audit(), T.Now).IsSuccess);
        _clock.UtcNow = T.Now.AddDays(3);
        var co = await new CheckOutHandler(_reservations, _rooms, Access(), _clock, _uow).Handle(new CheckOutCommand(T.Tenant, stay.Id, T.Audit()), default);
        Assert.True(co.IsSuccess, co.IsFailure ? co.Error.Code : "");
        Assert.Equal(FolioStatus.Closed, _folios.Items[splitId].Status);
        Assert.Equal(FolioStatus.Closed, main.Status);
    }

    private async Task<Guid> Account(string currency = "EUR", string code = "ACME")
    {
        var id = Guid.NewGuid();
        var r = await new DefineCityLedgerAccountHandler(_ledger, _clock, _uow).Handle(new DefineCityLedgerAccountCommand(T.Tenant, id, code, "Acme Ltd", currency, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : string.Empty);
        return id;
    }

    private Task<Result<decimal>> ToLedger(Guid folio, Guid account, Guid? entry = null) =>
        new TransferFolioToCityLedgerHandler(_folios, _ledger, _clock, _uow).Handle(new TransferFolioToCityLedgerCommand(T.Tenant, folio, account, entry ?? Guid.NewGuid(), T.Audit()), default);

    private Task<Result<decimal>> Settle(Guid account, decimal amount, string method = "BankTransfer", Guid? entry = null) =>
        new SettleCityLedgerHandler(_ledger, _clock, _uow).Handle(new SettleCityLedgerCommand(T.Tenant, account, entry ?? Guid.NewGuid(), method, amount, T.Audit()), default);

    [Fact]
    public async Task City_ledger_receives_the_folio_balance_and_settles_up_to_the_balance()
    {
        var type = NewType();
        var (stay, main) = await Stay(type);
        var account = await Account();
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await new DefineCityLedgerAccountHandler(_ledger, _clock, _uow).Handle(new DefineCityLedgerAccountCommand(T.Tenant, account, "ACME", "Başka", "EUR", T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.CodeTaken, (await new DefineCityLedgerAccountHandler(_ledger, _clock, _uow).Handle(new DefineCityLedgerAccountCommand(T.Tenant, Guid.NewGuid(), "ACME", "x", "EUR", T.Audit()), default)).Error);

        var entry = Guid.NewGuid();
        Assert.Equal(300m, (await ToLedger(main.Id, account, entry)).Value);
        Assert.Equal(300m, (await ToLedger(main.Id, account, entry)).Value); // idempotent
        Assert.Equal(0m, main.Balance);
        Assert.Equal(300m, _ledger.Items[account].Balance);
        Assert.Equal(HotelErrors.CityLedgerNothingToTransfer, (await ToLedger(main.Id, account)).Error);
        Assert.Equal(1, main.Entries.Count(e => e.Kind == FolioEntryKind.CityLedger));

        Assert.Equal(HotelErrors.EntryNotReversible, main.RequestReversal(Guid.NewGuid(), entry, "x", T.Audit(), T.Now).Error); // cari satırı düzeltilemez
        Assert.Equal(HotelErrors.InvalidEntryKind, main.TakePayment(Guid.NewGuid(), FolioEntryKind.CityLedger, Money.Of(1m, "EUR"), false, null, null, null, T.Audit(), T.Now).Error);

        var pay = Guid.NewGuid();
        Assert.Equal(200m, (await Settle(account, 100m, "Card", pay)).Value);
        Assert.Equal(200m, (await Settle(account, 100m, "Card", pay)).Value); // idempotent
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Settle(account, 150m, "Card", pay)).Error);
        Assert.Equal(HotelErrors.CityLedgerOverSettlement, (await Settle(account, 200.01m)).Error);
        Assert.Equal(HotelErrors.InvalidSettlementMethod, (await Settle(account, 10m, "Cash")).Error);
        Assert.Equal(HotelErrors.InvalidAmount, (await Settle(account, 0m)).Error);
        Assert.Equal(0m, (await Settle(account, 200m)).Value);
        Assert.Equal(HotelErrors.CityLedgerOverSettlement, (await Settle(account, 0.01m)).Error);
        _ = stay;
    }

    [Fact]
    public async Task City_ledger_currency_must_match_the_folio()
    {
        var type = NewType();
        var (_, main) = await Stay(type);
        var gbp = await Account("GBP", "GBP1");
        Assert.Equal(HotelErrors.CityLedgerCurrencyMismatch, (await ToLedger(main.Id, gbp)).Error);
        Assert.Equal(HotelErrors.CityLedgerNotFound, (await ToLedger(main.Id, Guid.NewGuid())).Error);
        Assert.Equal(300m, main.Balance);
    }

    // ---- Spec 063 tanım düzenleme ----

    [Fact]
    public async Task Room_type_edit_changes_name_and_occupancy_only_and_deactivation_is_guarded()
    {
        var type = NewType();
        var update = new UpdateRoomTypeHandler(_types, _clock, _uow);
        Assert.True((await update.Handle(new UpdateRoomTypeCommand(T.Tenant, type.Id, "Deluxe", 3, T.Audit()), default)).IsSuccess);
        Assert.Equal(("Deluxe", 3, 100m), (type.Name, type.MaxOccupancy, type.NightlyRate.Amount));
        Assert.Equal(HotelErrors.InvalidOccupancy, (await update.Handle(new UpdateRoomTypeCommand(T.Tenant, type.Id, "Deluxe", 0, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.NameRequired, (await update.Handle(new UpdateRoomTypeCommand(T.Tenant, type.Id, " ", 2, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.RoomTypeNotFound, (await update.Handle(new UpdateRoomTypeCommand(T.Tenant, Guid.NewGuid(), "x", 2, T.Audit()), default)).Error);

        var room = Room.Restore(Guid.NewGuid(), T.Tenant, "101", 1, type.Id, HousekeepingStatus.Clean, null);
        _rooms.Add(room);
        var toggle = new SetRoomTypeActiveHandler(_types, _rooms, _reservations, _clock, _uow);
        Assert.Equal(HotelErrors.RoomTypeInUse, (await toggle.Handle(new SetRoomTypeActiveCommand(T.Tenant, type.Id, false, T.Audit()), default)).Error); // aktif oda var
        var booking = (await Reserve(type, 1, 2)).Value;
        var setRoom = new SetRoomActiveHandler(_rooms, _reservations, _clock, _uow);
        Assert.True((await setRoom.Handle(new SetRoomActiveCommand(T.Tenant, room.Id, false, T.Audit()), default)).IsSuccess);
        Assert.False(room.IsSellable);
        Assert.Equal(HotelErrors.RoomTypeInUse, (await toggle.Handle(new SetRoomTypeActiveCommand(T.Tenant, type.Id, false, T.Audit()), default)).Error); // açık rezervasyon var
        await new CancelReservationHandler(_reservations, _clock, _uow).Handle(new CancelReservationCommand(T.Tenant, booking, T.Audit()), default);
        Assert.True((await toggle.Handle(new SetRoomTypeActiveCommand(T.Tenant, type.Id, false, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.RoomTypeInactive, (await Reserve(type, 1, 2)).Error);
        Assert.True((await toggle.Handle(new SetRoomTypeActiveCommand(T.Tenant, type.Id, true, T.Audit()), default)).IsSuccess);
        Assert.True((await toggle.Handle(new SetRoomTypeActiveCommand(T.Tenant, type.Id, true, T.Audit()), default)).IsSuccess); // tekrar etkisiz
    }

    [Fact]
    public async Task Room_edit_checks_unique_number_and_occupied_room_cannot_be_deactivated()
    {
        var type = NewType();
        var a = Room.Restore(Guid.NewGuid(), T.Tenant, "101", 1, type.Id, HousekeepingStatus.Clean, null);
        var b = Room.Restore(Guid.NewGuid(), T.Tenant, "102", 1, type.Id, HousekeepingStatus.Clean, null);
        _rooms.Add(a);
        _rooms.Add(b);
        var update = new UpdateRoomHandler(_rooms, _clock, _uow);
        Assert.Equal(HotelErrors.CodeTaken, (await update.Handle(new UpdateRoomCommand(T.Tenant, a.Id, "102", 1, T.Audit()), default)).Error);
        Assert.True((await update.Handle(new UpdateRoomCommand(T.Tenant, a.Id, "101", 2, T.Audit()), default)).IsSuccess); // yalnız kat
        Assert.Equal(2, a.Floor);
        Assert.Equal(HotelErrors.InvalidFloor, (await update.Handle(new UpdateRoomCommand(T.Tenant, a.Id, "101", 999, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.RoomNotFound, (await update.Handle(new UpdateRoomCommand(T.Tenant, Guid.NewGuid(), "103", 1, T.Audit()), default)).Error);

        var (stay, room) = CheckedIn(type, 0, 2);
        var setRoom = new SetRoomActiveHandler(_rooms, _reservations, _clock, _uow);
        Assert.Equal(HotelErrors.RoomInUse, (await setRoom.Handle(new SetRoomActiveCommand(T.Tenant, room.Id, false, T.Audit()), default)).Error);
        Assert.True(room.Active);
        Assert.True((await setRoom.Handle(new SetRoomActiveCommand(T.Tenant, b.Id, false, T.Audit()), default)).IsSuccess);
        Assert.Equal(ReservationStatus.CheckedIn, stay.Status);
        // pasif oda girişe uygun değil
        var newStay = Reservation.Request(Guid.NewGuid(), T.Tenant, type, T.Today, T.Today.AddDays(1), 1, ReservationSource.FrontDesk, Guid.NewGuid(), null, T.Today, T.Audit(), T.Now).Value;
        Assert.Equal(HotelErrors.RoomNotReady, newStay.CheckIn(b, false, T.Today, T.Audit(), T.Now).Error);
    }
}
