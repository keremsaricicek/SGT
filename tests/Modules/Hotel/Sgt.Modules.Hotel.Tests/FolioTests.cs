using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Settings;
using Sgt.Modules.Hotel.Application.Setup;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 042: folio, ödeme, ters kayıt, check-out; bellek içi sahtelerle.</summary>
public sealed class FolioTests
{
    private readonly FakeRoomTypes _types = new();
    private readonly FakeRooms _rooms = new();
    private readonly FakeReservations _reservations = new();
    private readonly FakeFolios _folios = new();
    private readonly FakeTax _tax = new();
    private readonly FakeRates _rates = new();
    private readonly FakeCompGuard _comp = new();
    private readonly FakeGuests _guests = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private FolioAccess Access() => new(_folios, _clock);

    private async Task<(Guid Reservation, Guid Room)> InHouse(int nights = 3, string currency = "EUR", decimal rate = 100m, Guid? player = null, int arrivalOffset = 0, Guid? guestPlayer = null)
    {
        var type = RoomType.Define(Guid.NewGuid(), T.Tenant, $"T{_types.Items.Count}", "S", 2, currency, rate, 10m, T.Audit(), T.Now).Value;
        _types.Add(type);
        var room = Room.Restore(Guid.NewGuid(), T.Tenant, $"{_rooms.Items.Count + 100}", 1, type.Id, HousekeepingStatus.Clean, null);
        _rooms.Add(room);
        var source = player is null ? ReservationSource.FrontDesk : ReservationSource.CasinoHost;
        var guestId = Guid.NewGuid();
        var guest = Guest.Restore(guestId, T.Tenant, "A", "B", "TR", null, GuestDocumentType.Passport, "X1", null, player);
        _guests.Add(guest);
        var r = Reservation.Request(Guid.NewGuid(), T.Tenant, type, T.Today.AddDays(arrivalOffset), T.Today.AddDays(arrivalOffset + nights), 1, source, guestId, player, T.Today.AddDays(arrivalOffset), T.Audit(), T.Now).Value;
        if (source != ReservationSource.FrontDesk)
        {
            r.Decide(true, T.Audit(), T.Now);
        }

        if (guestPlayer is { } copied)
        {
            Assert.True(r.AssignGuest(Guid.NewGuid(), copied, T.Audit(), T.Now).IsSuccess); // misafir kaydından kopyalanan oyuncu bağı
        }

        Assert.True(r.CheckIn(room, false, T.Today.AddDays(arrivalOffset), T.Audit(), T.Now).IsSuccess);
        _reservations.Add(r);
        return (r.Id, room.Id);
    }

    private Task<Result<int>> Nights(Guid res) => new PostNightsHandler(_reservations, Access(), _clock, _uow).Handle(new PostNightsCommand(T.Tenant, res, T.Audit()), default);

    private Task<Result<PaymentResult>> Pay(Guid res, decimal amount, string method = "Cash", string? currency = null, bool deposit = false, Guid? id = null) =>
        new TakePaymentHandler(_reservations, Access(), new CurrencyConverter(_rates, _clock), new CompPaymentAuthorizer(_comp, _guests), _clock, _uow)
            .Handle(new TakePaymentCommand(T.Tenant, res, id ?? Guid.NewGuid(), method, amount, currency, deposit, T.Audit()), default);

    private Task<Result<Guid>> Charge(Guid res, decimal amount, string kind = "Spa", Guid? id = null, string text = "Masaj") =>
        new PostChargeHandler(_reservations, Access(), _tax, _clock, _uow).Handle(new PostChargeCommand(T.Tenant, res, id ?? Guid.NewGuid(), kind, amount, text, T.Audit()), default);

    private Task<Result> CheckOut(Guid res) => new CheckOutHandler(_reservations, _rooms, Access(), _clock, _uow).Handle(new CheckOutCommand(T.Tenant, res, T.Audit()), default);

    [Fact]
    public async Task Nights_Are_Deterministic_Idempotent_And_Capped_At_Departure()
    {
        var (res, _) = await InHouse(nights: 3);
        Assert.Equal(1, (await Nights(res)).Value); // yalnız bugün (ilk gece)
        Assert.Equal(0, (await Nights(res)).Value);
        _clock.UtcNow = T.Now.AddDays(10);
        Assert.Equal(2, (await Nights(res)).Value); // çıkıştan önceki son geceye kadar
        Assert.Equal(0, (await Nights(res)).Value);
        var folio = _folios.Items[res];
        Assert.Equal(3, folio.Entries.Count);
        Assert.Equal(300m, folio.DebitTotal);
        Assert.Equal(Math.Round(300m - (300m / 1.1m), 2), folio.TaxTotal);
        Assert.Equal(NightPoster.NightEntryId(res, T.Today), NightPoster.NightEntryId(res, T.Today));
        Assert.NotEqual(NightPoster.NightEntryId(res, T.Today), NightPoster.NightEntryId(res, T.Today.AddDays(1)));
    }

    [Fact]
    public async Task Charges_Validate_Kind_Amount_Tax_And_Are_Idempotent()
    {
        var (res, _) = await InHouse();
        var s = await new ProposeTaxRateHandler(_tax, _clock, _uow).Handle(new ProposeTaxRateCommand(T.Tenant, Guid.NewGuid(), 5m, T.Audit()), default);
        var proposer = T.Audit();
        var pid = Guid.NewGuid();
        await new ProposeTaxRateHandler(_tax, _clock, _uow).Handle(new ProposeTaxRateCommand(T.Tenant, pid, 8m, proposer), default);
        Assert.Equal(FourEyesDecision.SameUser, (await new DecideTaxRateHandler(_tax, _clock, _uow).Handle(new DecideTaxRateCommand(T.Tenant, pid, true, proposer), default)).Error);
        Assert.True((await new DecideTaxRateHandler(_tax, _clock, _uow).Handle(new DecideTaxRateCommand(T.Tenant, pid, true, T.Audit()), default)).IsSuccess);
        Assert.True(s.IsSuccess);
        Assert.Equal(8m, await _tax.CurrentDefault(T.Tenant, default));

        var id = Guid.NewGuid();
        Assert.True((await Charge(res, 50m, "Spa", id)).IsSuccess);
        Assert.True((await Charge(res, 50m, "Spa", id)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Charge(res, 60m, "Spa", id)).Error);
        Assert.Equal(8m, _folios.Items[res].FindEntry(id)!.TaxRatePercent);
        var fb = (await Charge(res, 20m, "FoodBeverage")).Value;
        Assert.Equal(0m, _folios.Items[res].FindEntry(fb)!.TaxRatePercent);
        Assert.Equal(HotelErrors.InvalidEntryKind, (await Charge(res, 10m, "RoomCharge")).Error);
        Assert.Equal(HotelErrors.InvalidEntryKind, (await Charge(res, 10m, "Cash")).Error);
        Assert.Equal(HotelErrors.InvalidAmount, (await Charge(res, 10.005m)).Error);
        Assert.Equal(HotelErrors.InvalidAmount, (await Charge(res, 0m)).Error);
        Assert.Equal(HotelErrors.InvalidDescription, (await Charge(res, 10m, text: " ")).Error);
        Assert.Equal(HotelErrors.ReservationNotFound, (await Charge(Guid.NewGuid(), 10m)).Error);
    }

    [Fact]
    public async Task Charge_Requires_In_House_Stay()
    {
        var type = RoomType.Define(Guid.NewGuid(), T.Tenant, "X", "S", 2, "EUR", 100m, 10m, T.Audit(), T.Now).Value;
        _types.Add(type);
        var r = Reservation.Request(Guid.NewGuid(), T.Tenant, type, T.Today, T.Today.AddDays(1), 1, ReservationSource.FrontDesk, null, null, T.Today, T.Audit(), T.Now).Value;
        _reservations.Add(r);
        Assert.Equal(HotelErrors.StayNotInHouse, (await Charge(r.Id, 10m)).Error);
        Assert.Equal(HotelErrors.StayNotInHouse, (await Pay(r.Id, 10m)).Error);
        Assert.True((await Pay(r.Id, 500m, deposit: true)).IsSuccess); // depozito Onaylı rezervasyonda alınabilir ve bakiyeyi aşabilir
        Assert.Equal(-500m, _folios.Items[r.Id].Balance);
    }

    [Fact]
    public async Task Payments_Partial_Overpay_And_Idempotent_With_Stored_Amount()
    {
        var (res, _) = await InHouse();
        await Nights(res); // 100 EUR
        var id = Guid.NewGuid();
        var first = await Pay(res, 40m, id: id);
        Assert.Equal(60m, first.Value.Balance);
        Assert.Equal(60m, (await Pay(res, 40m, id: id)).Value.Balance); // tekrar: saklanan sonuç
        Assert.Single(_folios.Items[res].Entries, e => e.Id == id);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Pay(res, 41m, id: id)).Error);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Pay(res, 40m, "Card", id: id)).Error);
        Assert.Equal(HotelErrors.OverPayment, (await Pay(res, 60.01m)).Error);
        Assert.Equal(HotelErrors.InvalidPayment, (await Pay(res, 0m)).Error);
        Assert.Equal(HotelErrors.InvalidEntryKind, (await Pay(res, 5m, "Spa")).Error);
        Assert.Equal(HotelErrors.UnsupportedCurrency, (await Pay(res, 5m, currency: "JPY")).Error);
        Assert.Equal(0m, (await Pay(res, 60m, "Card")).Value.Balance);
    }

    [Fact]
    public async Task Foreign_Currency_Payment_Uses_Config_Rates_And_Stores_Original()
    {
        var (res, _) = await InHouse();
        await Nights(res); // 100 EUR
        Assert.Equal(HotelErrors.ExchangeRateMissing, (await Pay(res, 1000m, currency: "TRY")).Error);
        _rates.Rates["EUR"] = (39m, 40m);
        _rates.Rates["USD"] = (36m, 37m);
        var id = Guid.NewGuid();
        var tryPay = await Pay(res, 2000m, currency: "TRY", id: id); // 2000 / 40 = 50 EUR
        Assert.Equal(50m, tryPay.Value.FolioAmount);
        Assert.Equal(0.025m, tryPay.Value.Rate);
        var usd = await Pay(res, 10m, currency: "USD"); // 10*36/40 = 9.00 EUR
        Assert.Equal(9m, usd.Value.FolioAmount);
        _rates.Rates["EUR"] = (50m, 60m); // kur sonradan değişse de saklanan tutar döner
        Assert.Equal(50m, (await Pay(res, 2000m, currency: "TRY", id: id)).Value.FolioAmount);
        var entry = _folios.Items[res].FindEntry(id)!;
        Assert.Equal("TRY", entry.Original!.Currency);
        Assert.Equal(2000m, entry.Original.Amount);
        Assert.Equal(41m, _folios.Items[res].Balance);
    }

    [Fact]
    public async Task Comp_Payment_Needs_Player_And_Guard()
    {
        var (noPlayer, _) = await InHouse();
        await Nights(noPlayer);
        Assert.Equal(HotelErrors.CompPlayerRequired, (await Pay(noPlayer, 10m, "Comp")).Error);
        var (res, _) = await InHouse(player: Guid.NewGuid());
        await Nights(res);
        Assert.Equal(HotelErrors.CompInsufficient, (await Pay(res, 10m, "Comp")).Error);
        _comp.Outcome = Result.Success();
        Assert.True((await Pay(res, 10m, "Comp")).IsSuccess);
        Assert.NotNull(_folios.Items[res].Entries.Single(e => e.Kind == FolioEntryKind.Comp).PlayerId);
        Assert.Equal(HotelErrors.InvalidPayment, (await Pay(res, 10m, "Comp", deposit: true)).Error);
    }

    [Fact]
    public async Task Comp_Payment_Refused_When_Player_Only_Copied_From_Guest()
    {
        _comp.Outcome = Result.Success();
        var (res, _) = await InHouse(guestPlayer: Guid.NewGuid());
        await Nights(res);
        Assert.NotNull(_reservations.Items[res].PlayerId);
        Assert.Equal(HotelErrors.CompNotFromCasinoRequest, (await Pay(res, 10m, "Comp")).Error);
    }

    [Fact]
    public async Task Comp_Cannot_Be_Spent_After_Guest_Swapped_To_Unlinked_Guest()
    {
        _comp.Outcome = Result.Success();
        var playerA = Guid.NewGuid();
        var (res, _) = await InHouse(player: playerA);
        await Nights(res);
        var reservation = _reservations.Items[res];
        var guestX = Guest.Restore(Guid.NewGuid(), T.Tenant, "X", "Y", "TR", null, GuestDocumentType.Passport, "X9", null, null);
        _guests.Add(guestX);
        // Alan katmanı değişimi reddeder...
        var type = RoomType.Define(Guid.NewGuid(), T.Tenant, "ZZ", "S", 2, "EUR", 100m, 10m, T.Audit(), T.Now).Value;
        var approved = Reservation.Request(Guid.NewGuid(), T.Tenant, type, T.Today.AddDays(1), T.Today.AddDays(2), 1, ReservationSource.CasinoHost, null, playerA, T.Today, T.Audit(), T.Now).Value;
        approved.Decide(true, T.Audit(), T.Now);
        Assert.True(approved.AssignGuest(Guid.NewGuid(), playerA, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(HotelErrors.GuestChangeForbidden, approved.AssignGuest(guestX.Id, null, T.Audit(), T.Now).Error);
        Assert.True(approved.AssignGuest(Guid.NewGuid(), playerA, T.Audit(), T.Now).IsSuccess); // aynı oyuncuya bağlı misafir serbest
        // ...ve savunma derinliği: kayıt yine de bağsız misafire işaret ederse (eski veri) ödeme sırasında yeniden denetlenir.
        var stale = Reservation.Restore(
            reservation.Id, reservation.TenantId, reservation.RoomTypeId, reservation.Arrival, reservation.Departure, 1, reservation.NightlyRate, reservation.TaxRatePercent,
            reservation.Source, reservation.Status, reservation.RequestedBy, reservation.CreatedAt, guestX.Id, playerA, reservation.RoomId, reservation.Decision, reservation.CheckedInAt, null);
        _reservations.Items[res] = stale;
        Assert.Equal(HotelErrors.CompGuestMismatch, (await Pay(res, 10m, "Comp")).Error);
    }

    [Fact]
    public async Task Reversal_Is_FourEyes_Once_Opposite_And_Keeps_Balance_Consistent()
    {
        var (res, _) = await InHouse();
        await Nights(res);
        var pay = (await Pay(res, 100m)).Value.PaymentId;
        var requester = T.Audit();
        var request = Guid.NewGuid();
        var handler = new RequestReversalHandler(_folios, _clock, _uow);
        var decide = new DecideReversalHandler(_folios, _clock, _uow);
        Assert.Equal(HotelErrors.NoteRequired, (await handler.Handle(new RequestReversalCommand(T.Tenant, res, request, pay, " ", requester), default)).Error);
        Assert.True((await handler.Handle(new RequestReversalCommand(T.Tenant, res, request, pay, "Yanlış kart", requester), default)).IsSuccess);
        Assert.True((await handler.Handle(new RequestReversalCommand(T.Tenant, res, request, pay, "Yanlış kart", requester), default)).IsSuccess);
        Assert.Equal(HotelErrors.EntryNotReversible, (await handler.Handle(new RequestReversalCommand(T.Tenant, res, Guid.NewGuid(), pay, "Tekrar", requester), default)).Error);
        Assert.Equal(HotelErrors.ReversalPending, await CheckOutError(res)); // bekleyen istek: kapanmaz
        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideReversalCommand(T.Tenant, res, request, true, requester), default)).Error);
        Assert.True((await decide.Handle(new DecideReversalCommand(T.Tenant, res, request, true, T.Audit()), default)).IsSuccess);

        var folio = _folios.Items[res];
        var reversal = folio.Entries.Single(e => e.IsReversal);
        Assert.Equal(EntryDirection.Debit, reversal.Direction);
        Assert.Equal(pay, reversal.ReversesEntryId);
        Assert.Equal(100m, folio.Balance);
        Assert.Equal(HotelErrors.EntryNotReversible, (await handler.Handle(new RequestReversalCommand(T.Tenant, res, Guid.NewGuid(), reversal.Id, "Ters kayıt", T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.EntryNotReversible, (await handler.Handle(new RequestReversalCommand(T.Tenant, res, Guid.NewGuid(), pay, "İkinci kez", T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.EntryNotFound, (await handler.Handle(new RequestReversalCommand(T.Tenant, res, Guid.NewGuid(), Guid.NewGuid(), "Yok", T.Audit()), default)).Error);
    }

    private async Task<Error> CheckOutError(Guid res) => (await CheckOut(res)).Error;

    [Fact]
    public async Task Rejected_Reversal_Adds_No_Entry_And_Allows_New_Request()
    {
        var (res, _) = await InHouse();
        await Nights(res);
        var charge = (await Charge(res, 30m)).Value;
        var request = Guid.NewGuid();
        await new RequestReversalHandler(_folios, _clock, _uow).Handle(new RequestReversalCommand(T.Tenant, res, request, charge, "Hata", T.Audit()), default);
        Assert.True((await new DecideReversalHandler(_folios, _clock, _uow).Handle(new DecideReversalCommand(T.Tenant, res, request, false, T.Audit()), default)).IsSuccess);
        Assert.DoesNotContain(_folios.Items[res].Entries, e => e.IsReversal);
        Assert.True((await new RequestReversalHandler(_folios, _clock, _uow).Handle(new RequestReversalCommand(T.Tenant, res, Guid.NewGuid(), charge, "Yine", T.Audit()), default)).IsSuccess);
    }

    [Fact]
    public async Task CheckOut_Requires_Zero_Balance_Closes_Folio_And_Dirties_Room()
    {
        var (res, room) = await InHouse(nights: 2);
        Assert.Equal(HotelErrors.FolioNotSettled, await CheckOutError(res)); // gecelerin tamamı yazılır, ödeme yok
        _clock.UtcNow = T.Now.AddDays(2);
        Assert.Equal(HotelErrors.FolioNotSettled, await CheckOutError(res));
        Assert.Equal(200m, _folios.Items[res].Balance);
        Assert.Equal(ReservationStatus.CheckedIn, _reservations.Items[res].Status);
        await Pay(res, 200m);
        Assert.True((await CheckOut(res)).IsSuccess);
        Assert.True((await CheckOut(res)).IsSuccess);
        Assert.Equal(FolioStatus.Closed, _folios.Items[res].Status);
        Assert.Equal(ReservationStatus.CheckedOut, _reservations.Items[res].Status);
        Assert.Equal(HousekeepingStatus.Dirty, _rooms.Items[room].Status);
        Assert.Equal(HotelErrors.StayNotInHouse, (await Charge(res, 1m)).Error);
    }

    [Fact]
    public async Task Deposit_Offsets_Balance_At_CheckOut_And_Excess_Needs_Refund()
    {
        var (res, _) = await InHouse(nights: 1);
        await Pay(res, 150m, deposit: true);
        Assert.Equal(HotelErrors.FolioNotSettled, await CheckOutError(res)); // 100 borç, 150 alacak
        var dep = _folios.Items[res].Entries.Single(e => e.IsDeposit).Id;
        var request = Guid.NewGuid();
        await new RequestReversalHandler(_folios, _clock, _uow).Handle(new RequestReversalCommand(T.Tenant, res, request, dep, "İade", T.Audit()), default);
        await new DecideReversalHandler(_folios, _clock, _uow).Handle(new DecideReversalCommand(T.Tenant, res, request, true, T.Audit()), default);
        await Pay(res, 100m);
        Assert.True((await CheckOut(res)).IsSuccess);
    }

    [Fact]
    public async Task Balance_Equals_Sum_Of_Entries_Under_Random_Operations()
    {
        var rnd = new Random(42);
        var (res, _) = await InHouse(nights: 5);
        _clock.UtcNow = T.Now.AddDays(5);
        await Nights(res);
        for (var i = 0; i < 60; i++)
        {
            var folio = _folios.Items[res];
            switch (rnd.Next(4))
            {
                case 0:
                    await Charge(res, rnd.Next(1, 500) / 10m);
                    break;
                case 1:
                    await Pay(res, rnd.Next(1, 2000) / 10m);
                    break;
                case 2:
                    await Pay(res, rnd.Next(1, 300) / 10m, deposit: true);
                    break;
                default:
                    var target = folio.Entries.Where(e => !e.IsReversal && !folio.Entries.Any(x => x.ReversesEntryId == e.Id)).OrderBy(_ => rnd.Next()).FirstOrDefault();
                    if (target is not null)
                    {
                        var rq = Guid.NewGuid();
                        await new RequestReversalHandler(_folios, _clock, _uow).Handle(new RequestReversalCommand(T.Tenant, res, rq, target.Id, "Düzeltme", T.Audit()), default);
                        await new DecideReversalHandler(_folios, _clock, _uow).Handle(new DecideReversalCommand(T.Tenant, res, rq, rnd.Next(2) == 0, T.Audit()), default);
                    }

                    break;
            }

            var f = _folios.Items[res];
            Assert.Equal(f.Entries.Sum(e => e.NetAmount), f.Balance);
            Assert.Equal(f.Entries.Where(e => e.Direction == EntryDirection.Debit).Sum(e => e.Amount.Amount) - f.Entries.Where(e => e.Direction == EntryDirection.Credit).Sum(e => e.Amount.Amount), f.Balance);
            Assert.All(f.Entries, e => Assert.True(e.Amount.Amount > 0));
        }
    }
}
