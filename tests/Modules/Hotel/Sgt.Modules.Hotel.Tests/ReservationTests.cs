using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Setup;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 041: oda tipi, oda, misafir, rezervasyon, giriş; bellek içi sahtelerle.</summary>
public sealed class ReservationTests
{
    private readonly FakeRoomTypes _types = new();
    private readonly FakeRooms _rooms = new();
    private readonly FakeGuests _guests = new();
    private readonly FakeReservations _reservations = new();
    private readonly FakeRatePlans _plans = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private AvailabilityGuard Guard() => new(_rooms, _reservations);

    private async Task<Guid> Type(string code = "STD", int max = 2, decimal rate = 100m)
    {
        var id = Guid.NewGuid();
        var r = await new DefineRoomTypeHandler(_types, _clock, _uow).Handle(new DefineRoomTypeCommand(T.Tenant, id, code, "Standart", max, "EUR", rate, 10m, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        return id;
    }

    private async Task<Room> Room(Guid typeId, string number, HousekeepingStatus status = HousekeepingStatus.Clean)
    {
        var id = Guid.NewGuid();
        var r = await new DefineRoomHandler(_rooms, _types, _clock, _uow).Handle(new DefineRoomCommand(T.Tenant, id, number, 1, typeId, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        var room = _rooms.Items[id];
        var restored = Domain.Room.Restore(room.Id, room.TenantId, room.Number, room.Floor, room.RoomTypeId, status, null);
        _rooms.Items[id] = restored;
        return restored;
    }

    private async Task<Guid> Guest(string doc = "P1234567")
    {
        var id = Guid.NewGuid();
        var r = await new RegisterGuestHandler(_guests, _clock, _uow).Handle(
            new RegisterGuestCommand(T.Tenant, id, "Ayşe", "Demir", "tr", new DateOnly(1990, 1, 1), "Passport", doc, "+90 555 000 00 00", T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        return id;
    }

    private Task<Result<Guid>> Reserve(Guid typeId, int fromOffset = 0, int nights = 2, Guid? guest = null, Guid? id = null, int adults = 1, UserId? actor = null) =>
        new CreateReservationHandler(_reservations, _types, _guests, Guard(), new Sgt.Modules.Hotel.Application.Pricing.StayPricer(_plans), _clock, _uow).Handle(
            new CreateReservationCommand(T.Tenant, id ?? Guid.NewGuid(), typeId, T.Today.AddDays(fromOffset), T.Today.AddDays(fromOffset + nights), adults, guest, T.Audit(actor)), default);

    [Fact]
    public async Task RoomType_Validates_Code_Rate_Tax_And_Is_Idempotent()
    {
        var id = Guid.NewGuid();
        var handler = new DefineRoomTypeHandler(_types, _clock, _uow);
        Assert.True((await handler.Handle(new DefineRoomTypeCommand(T.Tenant, id, "DLX", "Deluxe", 3, "EUR", 150m, 10m, T.Audit()), default)).IsSuccess);
        Assert.True((await handler.Handle(new DefineRoomTypeCommand(T.Tenant, id, "DLX", "Deluxe", 3, "EUR", 150m, 10m, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, id, "DLX", "Deluxe", 3, "EUR", 151m, 10m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.CodeTaken, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "DLX", "Başka", 3, "EUR", 150m, 10m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.InvalidAmount, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "A1", "A", 2, "EUR", 0m, 10m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.InvalidAmount, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "A2", "A", 2, "EUR", 10.123m, 10m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.InvalidTaxRate, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "A3", "A", 2, "EUR", 10m, 101m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.UnsupportedCurrency, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "A4", "A", 2, "JPY", 10m, 1m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.InvalidOccupancy, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "A5", "A", 11, "EUR", 10m, 1m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.CodeInvalid, (await handler.Handle(new DefineRoomTypeCommand(T.Tenant, Guid.NewGuid(), "-x", "A", 2, "EUR", 10m, 1m, T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Room_Starts_Dirty_And_Number_Is_Unique()
    {
        var type = await Type();
        var handler = new DefineRoomHandler(_rooms, _types, _clock, _uow);
        var id = Guid.NewGuid();
        Assert.True((await handler.Handle(new DefineRoomCommand(T.Tenant, id, "101", 1, type, T.Audit()), default)).IsSuccess);
        Assert.Equal(HousekeepingStatus.Dirty, _rooms.Items[id].Status);
        Assert.Equal(HotelErrors.CodeTaken, (await handler.Handle(new DefineRoomCommand(T.Tenant, Guid.NewGuid(), "101", 1, type, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.RoomTypeNotFound, (await handler.Handle(new DefineRoomCommand(T.Tenant, Guid.NewGuid(), "102", 1, Guid.NewGuid(), T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Guest_Is_Validated_Unique_By_Document_And_View_Masks_Document()
    {
        var id = await Guest("P1234567");
        var register = new RegisterGuestHandler(_guests, _clock, _uow);
        Assert.Equal(HotelErrors.GuestDocumentTaken, (await register.Handle(
            new RegisterGuestCommand(T.Tenant, Guid.NewGuid(), "Ali", "Kaya", "TR", null, "Passport", "P1234567", null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.GuestInvalid, (await register.Handle(
            new RegisterGuestCommand(T.Tenant, Guid.NewGuid(), "Ali", "Kaya", "TUR", null, "Passport", "X1", null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.GuestInvalid, (await register.Handle(
            new RegisterGuestCommand(T.Tenant, Guid.NewGuid(), "Ali", "Kaya", "TR", T.Today.AddDays(1), "Passport", "X2", null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.GuestInvalid, (await register.Handle(
            new RegisterGuestCommand(T.Tenant, Guid.NewGuid(), "Ali", "Kaya", "TR", null, "Visa", "X3", null, T.Audit()), default)).Error);
        Assert.True((await register.Handle(new RegisterGuestCommand(T.Tenant, id, "Ayşe", "Demir", "TR", new DateOnly(1990, 1, 1), "passport", "P1234567", "+90 555 000 00 00", T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await register.Handle(
            new RegisterGuestCommand(T.Tenant, id, "Ayşe", "Başka", "TR", new DateOnly(1990, 1, 1), "Passport", "P1234567", null, T.Audit()), default)).Error);

        var view = await new GetGuestHandler(_guests).Handle(new GetGuestQuery(T.Tenant, id), default);
        Assert.Equal("4567", view!.DocumentLast4);
        Assert.DoesNotContain("P123", view.DocumentLast4, StringComparison.Ordinal);
        Assert.Empty((await new SearchGuestsHandler(_guests).Handle(new SearchGuestsQuery(T.Tenant, "D"), default)).Value.Items);
        Assert.Single((await new SearchGuestsHandler(_guests).Handle(new SearchGuestsQuery(T.Tenant, "Dem"), default)).Value.Items);
    }

    [Fact]
    public async Task Guest_search_pages_with_a_cursor_and_reports_has_more_instead_of_silently_truncating()
    {
        for (var i = 0; i < 5; i++)
        {
            _guests.Add(Sgt.Modules.Hotel.Domain.Guest.Restore(Guid.NewGuid(), T.Tenant, $"Ad{i}", "Yilmaz", "TR", null, GuestDocumentType.Passport, $"D{i}", null, null));
        }

        var handler = new SearchGuestsHandler(_guests);
        var first = (await handler.Handle(new SearchGuestsQuery(T.Tenant, "Yil", null, 2), default)).Value;
        Assert.True(first.HasMore);
        Assert.Equal(2, first.Items.Count);
        var second = (await handler.Handle(new SearchGuestsQuery(T.Tenant, "Yil", first.NextCursor, 2), default)).Value;
        var third = (await handler.Handle(new SearchGuestsQuery(T.Tenant, "Yil", second.NextCursor, 2), default)).Value;

        Assert.True(second.HasMore);
        Assert.False(third.HasMore);
        Assert.Null(third.NextCursor);
        Assert.Equal(5, first.Items.Concat(second.Items).Concat(third.Items).Select(g => g.Id).Distinct().Count());
        Assert.Equal(HotelErrors.InvalidCursor, (await handler.Handle(new SearchGuestsQuery(T.Tenant, "Yil", "bozuk!", 2), default)).Error);
    }

    [Fact]
    public async Task FrontDesk_Reservation_Is_Approved_And_Snapshots_Rate()
    {
        var type = await Type(rate: 120m);
        await Room(type, "101");
        var id = (await Reserve(type)).Value;
        var r = _reservations.Items[id];
        Assert.Equal(ReservationStatus.Approved, r.Status);
        Assert.Equal(120m, r.NightlyRate.Amount);
        Assert.Equal("EUR", r.Currency);
        Assert.Equal(10m, r.TaxRatePercent);
        Assert.Equal(2, r.Nights);
        Assert.Contains(type, _reservations.Locked);
        Assert.Contains(r.PendingChanges, c => c.Kind == "Created");
    }

    [Fact]
    public async Task Reservation_Rules_Dates_Occupancy_Idempotency()
    {
        var type = await Type(max: 2);
        await Room(type, "101");
        Assert.Equal(HotelErrors.InvalidStay, (await Reserve(type, fromOffset: -1)).Error);
        Assert.Equal(HotelErrors.InvalidStay, (await Reserve(type, nights: 0)).Error);
        Assert.Equal(HotelErrors.InvalidStay, (await Reserve(type, nights: 61)).Error);
        Assert.Equal(HotelErrors.InvalidOccupancy, (await Reserve(type, adults: 3)).Error);
        Assert.Equal(HotelErrors.RoomTypeNotFound, (await Reserve(Guid.NewGuid())).Error);
        Assert.Equal(HotelErrors.GuestNotFound, (await Reserve(type, guest: Guid.NewGuid())).Error);

        var id = Guid.NewGuid();
        Assert.True((await Reserve(type, id: id, nights: 2)).IsSuccess);
        Assert.True((await Reserve(type, id: id, nights: 2)).IsSuccess);
        Assert.Single(_reservations.Items);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await Reserve(type, id: id, nights: 3)).Error);
    }

    [Fact]
    public async Task Overbooking_Is_Rejected_And_Out_Of_Order_Rooms_Reduce_Inventory()
    {
        var type = await Type();
        await Room(type, "101");
        await Room(type, "102");
        await Room(type, "103", HousekeepingStatus.OutOfOrder);

        Assert.True((await Reserve(type, 0, 3)).IsSuccess);
        Assert.True((await Reserve(type, 1, 2)).IsSuccess);
        Assert.Equal(HotelErrors.NoAvailability, (await Reserve(type, 1, 1)).Error);
        Assert.True((await Reserve(type, 3, 1)).IsSuccess); // ilk rezervasyon 3. gece bitti (çıkış günü boş)
        var view = (await new AvailabilityHandler(_rooms, _reservations).Handle(new AvailabilityQuery(T.Tenant, type, T.Today, T.Today.AddDays(1)), default)).Value;
        Assert.Equal(2, view.SellableRooms);
        Assert.Equal(1, view.MinFree);
    }

    [Fact]
    public async Task Availability_Query_Rejects_Invalid_Or_Too_Wide_Ranges_Without_Overflow()
    {
        var type = await Type();
        var handler = new AvailabilityHandler(_rooms, _reservations);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new AvailabilityQuery(T.Tenant, type, T.Today, T.Today), default)).Error);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new AvailabilityQuery(T.Tenant, type, T.Today.AddDays(2), T.Today), default)).Error);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new AvailabilityQuery(T.Tenant, type, T.Today, T.Today.AddDays(Reservation.MaxNights + 1)), default)).Error);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new AvailabilityQuery(T.Tenant, type, DateOnly.MaxValue, DateOnly.MaxValue), default)).Error);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new AvailabilityQuery(T.Tenant, type, DateOnly.MinValue, DateOnly.MaxValue), default)).Error);
        Assert.True((await handler.Handle(new AvailabilityQuery(T.Tenant, type, T.Today, T.Today.AddDays(Reservation.MaxNights)), default)).IsSuccess);
    }

    [Fact]
    public async Task List_Rejects_Inverted_Or_Too_Wide_Arrival_Range()
    {
        var handler = new ListReservationsHandler(_reservations);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new ListReservationsQuery(T.Tenant, null, null, T.Today.AddDays(5), T.Today, null, null, 10), default)).Error);
        Assert.Equal(HotelErrors.InvalidRange, (await handler.Handle(new ListReservationsQuery(T.Tenant, null, null, T.Today, T.Today.AddDays(400), null, null, 10), default)).Error);
        Assert.True((await handler.Handle(new ListReservationsQuery(T.Tenant, null, null, T.Today, T.Today.AddDays(366), null, null, 10), default)).IsSuccess);
        Assert.True((await handler.Handle(new ListReservationsQuery(T.Tenant, null, null, null, T.Today, null, null, 10), default)).IsSuccess);
    }

    [Fact]
    public void Availability_Sweep_Matches_Per_Day_Count()
    {
        var stays = new[] { (T.Today, T.Today.AddDays(3)), (T.Today.AddDays(1), T.Today.AddDays(2)), (T.Today.AddDays(3), T.Today.AddDays(5)) };
        Assert.Equal(1, Availability.MinFree(3, stays, T.Today, T.Today.AddDays(5)));
        Assert.Equal(2, Availability.MinFree(3, stays, T.Today.AddDays(2), T.Today.AddDays(3)));
    }

    [Fact]
    public void Availability_MinFree_Uses_Checkout_Day_As_Free()
    {
        var stays = new[] { (T.Today, T.Today.AddDays(2)), (T.Today.AddDays(2), T.Today.AddDays(4)) };
        Assert.Equal(0, Availability.MinFree(1, stays, T.Today, T.Today.AddDays(4)));
        Assert.Equal(1, Availability.MinFree(1, stays, T.Today.AddDays(4), T.Today.AddDays(5)));
        Assert.Equal(-1, Availability.MinFree(1, new[] { (T.Today, T.Today.AddDays(1)), (T.Today, T.Today.AddDays(1)) }, T.Today, T.Today.AddDays(1)));
    }

    private async Task<Guid> CasinoRequest(Guid type, UserId requester)
    {
        var r = Reservation.Request(Guid.NewGuid(), T.Tenant, _types.Items[type], T.Today, T.Today.AddDays(1), 1, ReservationSource.CasinoHost, null, Guid.NewGuid(), T.Today, T.Audit(requester), T.Now);
        Assert.True(r.IsSuccess);
        _reservations.Add(r.Value);
        return r.Value.Id;
    }

    [Fact]
    public async Task List_Filters_By_Player()
    {
        var type = await Type();
        var player = Guid.NewGuid();
        var mine = Reservation.Request(Guid.NewGuid(), T.Tenant, _types.Items[type], T.Today, T.Today.AddDays(1), 1, ReservationSource.CasinoHost, null, player, T.Today, T.Audit(UserId.New()), T.Now);
        _reservations.Add(mine.Value);
        await Room(type, "101");
        Assert.True((await Reserve(type, 5, 1)).IsSuccess);

        var page = (await new ListReservationsHandler(_reservations).Handle(new ListReservationsQuery(T.Tenant, null, null, null, null, null, null, 10, player), default)).Value;
        Assert.Equal(mine.Value.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task Casino_Request_Needs_Different_Approver_And_Rechecks_Availability()
    {
        var type = await Type();
        await Room(type, "101");
        var host = UserId.New();
        var id = await CasinoRequest(type, host);
        Assert.Equal(ReservationStatus.Requested, _reservations.Items[id].Status);
        var decide = new DecideReservationHandler(_reservations, _guests, Guard(), _clock, _uow);

        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideReservationCommand(T.Tenant, id, true, T.Audit(host)), default)).Error);

        Assert.True((await Reserve(type, 0, 1)).IsSuccess); // son oda başkasına satıldı
        Assert.Equal(HotelErrors.NoAvailability, (await decide.Handle(new DecideReservationCommand(T.Tenant, id, true, T.Audit()), default)).Error);
        Assert.Equal(ReservationStatus.Requested, _reservations.Items[id].Status);
        Assert.True((await decide.Handle(new DecideReservationCommand(T.Tenant, id, false, T.Audit()), default)).IsSuccess);
        Assert.Equal(ReservationStatus.Rejected, _reservations.Items[id].Status);
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await decide.Handle(new DecideReservationCommand(T.Tenant, id, true, T.Audit()), default)).Error);
    }

    [Fact]
    public void Casino_Source_Without_Player_Is_Rejected()
    {
        var type = RoomType.Define(Guid.NewGuid(), T.Tenant, "STD", "S", 2, "EUR", 100m, 10m, T.Audit(), T.Now).Value;
        var r = Reservation.Request(Guid.NewGuid(), T.Tenant, type, T.Today, T.Today.AddDays(1), 1, ReservationSource.Marketing, null, null, T.Today, T.Audit(), T.Now);
        Assert.Equal(HotelErrors.SourcePlayerRequired, r.Error);
    }

    [Fact]
    public async Task Cancel_And_NoShow_Rules()
    {
        var type = await Type();
        await Room(type, "101");
        var id = (await Reserve(type, 0, 1)).Value;
        var noShow = new NoShowReservationHandler(_reservations, _clock, _uow);
        Assert.Equal(HotelErrors.NoShowTooEarly, (await noShow.Handle(new NoShowReservationCommand(T.Tenant, id, T.Audit()), default)).Error);
        _clock.UtcNow = T.Now.AddDays(1);
        Assert.True((await noShow.Handle(new NoShowReservationCommand(T.Tenant, id, T.Audit()), default)).IsSuccess);
        Assert.True((await noShow.Handle(new NoShowReservationCommand(T.Tenant, id, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.InvalidStatus, (await new CancelReservationHandler(_reservations, _clock, _uow).Handle(new CancelReservationCommand(T.Tenant, id, T.Audit()), default)).Error);

        _clock.UtcNow = T.Now;
        var other = (await Reserve(type, 5, 1)).Value;
        var cancel = new CancelReservationHandler(_reservations, _clock, _uow);
        Assert.True((await cancel.Handle(new CancelReservationCommand(T.Tenant, other, T.Audit()), default)).IsSuccess);
        Assert.True((await cancel.Handle(new CancelReservationCommand(T.Tenant, other, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.ReservationNotFound, (await cancel.Handle(new CancelReservationCommand(T.Tenant, Guid.NewGuid(), T.Audit()), default)).Error);
    }

    [Fact]
    public async Task CheckIn_Enforces_Guest_RoomType_Cleanliness_Occupancy_And_Date()
    {
        var type = await Type();
        var otherType = await Type("OTH");
        var room = await Room(type, "101");
        var dirty = await Room(type, "102", HousekeepingStatus.Dirty);
        var wrongType = await Room(otherType, "201");
        var guest = await Guest();
        var checkIn = new CheckInHandler(_reservations, _rooms, _clock, _uow);

        var future = (await Reserve(type, 1, 1, guest)).Value;
        Assert.Equal(HotelErrors.NotYetArrival, (await checkIn.Handle(new CheckInCommand(T.Tenant, future, room.Id, T.Audit()), default)).Error);

        var noGuest = (await Reserve(type, 0, 1)).Value;
        Assert.Equal(HotelErrors.GuestRequired, (await checkIn.Handle(new CheckInCommand(T.Tenant, noGuest, room.Id, T.Audit()), default)).Error);
        Assert.True((await new AssignGuestHandler(_reservations, _guests, _clock, _uow).Handle(new AssignGuestCommand(T.Tenant, noGuest, guest, T.Audit()), default)).IsSuccess);

        Assert.Equal(HotelErrors.RoomNotReady, (await checkIn.Handle(new CheckInCommand(T.Tenant, noGuest, dirty.Id, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.RoomTypeMismatch, (await checkIn.Handle(new CheckInCommand(T.Tenant, noGuest, wrongType.Id, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.RoomNotFound, (await checkIn.Handle(new CheckInCommand(T.Tenant, noGuest, Guid.NewGuid(), T.Audit()), default)).Error);
        Assert.True((await checkIn.Handle(new CheckInCommand(T.Tenant, noGuest, room.Id, T.Audit()), default)).IsSuccess);
        Assert.True((await checkIn.Handle(new CheckInCommand(T.Tenant, noGuest, room.Id, T.Audit()), default)).IsSuccess);
        Assert.Equal(ReservationStatus.CheckedIn, _reservations.Items[noGuest].Status);
        Assert.Equal(room.Id, _reservations.Items[noGuest].RoomId);

        var second = (await Reserve(type, 0, 1, guest)).Value;
        Assert.Equal(HotelErrors.RoomOccupied, (await checkIn.Handle(new CheckInCommand(T.Tenant, second, room.Id, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.InvalidStatus, (await new CancelReservationHandler(_reservations, _clock, _uow).Handle(new CancelReservationCommand(T.Tenant, noGuest, T.Audit()), default)).Error);
    }

    [Fact]
    public async Task List_Is_Cursor_Paged()
    {
        var type = await Type();
        for (var i = 0; i < 3; i++)
        {
            await Room(type, $"10{i}");
            await Reserve(type, i * 3, 1);
        }

        var page = (await new ListReservationsHandler(_reservations).Handle(new ListReservationsQuery(T.Tenant, null, null, null, null, null, null, 2), default)).Value;
        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextBeforeId);
    }

    private sealed class KnownPlayer : Sgt.Modules.CasinoPlayer.Contracts.IPlayerStatusQuery
    {
        public Task<Sgt.Modules.CasinoPlayer.Contracts.PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult<Sgt.Modules.CasinoPlayer.Contracts.PlayerStatusDto?>(new(playerId, "P-1", false));
    }

    [Fact]
    public async Task Link_Player_Requires_Matching_Document_And_Audits()
    {
        var guestId = await Guest();
        var player = Guid.NewGuid();
        var documents = new FakeDocumentMatch();
        var handler = new Sgt.Modules.Hotel.Application.Casino.LinkGuestPlayerHandler(_guests, new KnownPlayer(), documents, _clock, _uow);
        var command = new Sgt.Modules.Hotel.Application.Casino.LinkGuestPlayerCommand(T.Tenant, guestId, player, T.Audit());

        Assert.Equal(HotelErrors.PlayerDocumentMismatch, (await handler.Handle(command, default)).Error);
        Assert.Null(_guests.Items[guestId].PlayerId);

        documents.Outcome = true;
        Assert.True((await handler.Handle(command, default)).IsSuccess);
        Assert.Equal(player, _guests.Items[guestId].PlayerId);
        Assert.Contains(_guests.Items[guestId].PendingChanges, c => c.Kind == "GuestPlayerLinked");
    }
}
