using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Setup;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 068-074: rezervasyon değiştirme/garanti, oda değişimi, kapı kilidi, grup bloğu, paket, kat hizmetleri; bellek içi sahtelerle.</summary>
public sealed class FrontOfficeTests
{
    private readonly FakeRoomTypes _types = new();
    private readonly FakeRooms _rooms = new();
    private readonly FakeGuests _guests = new();
    private readonly FakeReservations _reservations = new();
    private readonly FakeRatePlans _plans = new();
    private readonly FakeFolios _folios = new();
    private readonly FakeTax _tax = new();
    private readonly FakeFrontOffice _office = new();
    private readonly FakeDoorLock _lock = new();
    private readonly FakeKeys _keys = new();
    private readonly FakePackages _packages;
    private readonly FakeBlocks _blocks;
    private readonly FakeTasks _tasks = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    public FrontOfficeTests()
    {
        _packages = new FakePackages(_office);
        _blocks = new FakeBlocks(_office, _reservations);
    }

    private AvailabilityGuard Guard() => new(_rooms, _reservations, _blocks, _clock);

    private StayPricer Pricer() => new(_plans);

    private FolioAccess Access() => new(_folios, _clock);

    private async Task<Guid> Type(string code = "STD", decimal rate = 100m)
    {
        var id = Guid.NewGuid();
        var r = await new DefineRoomTypeHandler(_types, _clock, _uow).Handle(new DefineRoomTypeCommand(T.Tenant, id, code, "Tip", 3, "EUR", rate, 10m, T.Audit()), default);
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

    private async Task<Guid> Guest()
    {
        var id = Guid.NewGuid();
        var r = await new RegisterGuestHandler(_guests, _clock, _uow).Handle(
            new RegisterGuestCommand(T.Tenant, id, "Ayşe", "Demir", "tr", new DateOnly(1990, 1, 1), "Passport", $"P{Guid.NewGuid():N}"[..9], "+90 555 000 00 00", T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        return id;
    }

    private async Task<Guid> Reserve(Guid typeId, int fromOffset = 0, int nights = 2, Guid? guest = null)
    {
        var r = await new CreateReservationHandler(_reservations, _types, _guests, Guard(), Pricer(), _clock, _uow).Handle(
            new CreateReservationCommand(T.Tenant, Guid.NewGuid(), typeId, T.Today.AddDays(fromOffset), T.Today.AddDays(fromOffset + nights), 1, guest, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        return r.Value;
    }

    private async Task<Guid> InHouse(Guid typeId, Room room, int nights = 3)
    {
        var id = await Reserve(typeId, 0, nights, await Guest());
        var r = await new CheckInHandler(_reservations, _rooms, _clock, _uow).Handle(new CheckInCommand(T.Tenant, id, room.Id, T.Audit()), default);
        Assert.True(r.IsSuccess, r.IsFailure ? r.Error.Code : "");
        return id;
    }

    private void PayDeposit(Guid reservationId, decimal amount)
    {
        var reservation = _reservations.Items[reservationId];
        var folio = Access().GetOrOpen(T.Tenant, reservation, T.Audit(), default).Result;
        Assert.True(folio.TakePayment(Guid.NewGuid(), FolioEntryKind.Cash, Money.Of(amount, "EUR"), true, null, null, null, T.Audit(), T.Now).IsSuccess);
    }

    // ---- Spec 068: garanti, değiştirme, çoklu oda ----

    [Fact]
    public async Task Guarantee_Is_Validated_Set_Once_And_Deposit_Gates_CheckIn()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var id = await Reserve(type, 0, 2, await Guest());
        var set = new SetGuaranteeHandler(_reservations, _office, _clock, _uow);

        Assert.Equal(HotelErrors.GuaranteeInvalid, (await set.Handle(new SetGuaranteeCommand(T.Tenant, id, "Deposit", 0m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.GuaranteeInvalid, (await set.Handle(new SetGuaranteeCommand(T.Tenant, id, "Card", 10m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.GuaranteeInvalid, (await set.Handle(new SetGuaranteeCommand(T.Tenant, id, "Bogus", 0m, T.Audit()), default)).Error);
        Assert.True((await set.Handle(new SetGuaranteeCommand(T.Tenant, id, "Deposit", 100m, T.Audit()), default)).IsSuccess);
        Assert.True((await set.Handle(new SetGuaranteeCommand(T.Tenant, id, "Deposit", 100m, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await set.Handle(new SetGuaranteeCommand(T.Tenant, id, "Deposit", 150m, T.Audit()), default)).Error);

        var checkIn = new CheckInHandler(_reservations, _rooms, _clock, _uow, _office, _folios);
        Assert.Equal(HotelErrors.DepositRequired, (await checkIn.Handle(new CheckInCommand(T.Tenant, id, room.Id, T.Audit()), default)).Error);
        PayDeposit(id, 60m);
        Assert.Equal(HotelErrors.DepositRequired, (await checkIn.Handle(new CheckInCommand(T.Tenant, id, room.Id, T.Audit()), default)).Error);
        PayDeposit(id, 40m);
        Assert.True((await checkIn.Handle(new CheckInCommand(T.Tenant, id, room.Id, T.Audit()), default)).IsSuccess);
    }

    [Fact]
    public async Task Modify_Replaces_Reservation_Links_It_Is_Idempotent_And_Ignores_The_Old_Stay_For_Availability()
    {
        var type = await Type();
        await Room(type, "101");
        var guest = await Guest();
        var id = await Reserve(type, 1, 2, guest);
        var modify = new ModifyReservationHandler(_reservations, _types, _folios, _office, Guard(), Pricer(), _clock, _uow);
        var newId = Guid.NewGuid();

        // Tek odalı otelde aynı günleri kapsayan değişiklik, eski kaydı saymadığı için başarılı olur.
        var cmd = new ModifyReservationCommand(T.Tenant, id, newId, type, T.Today.AddDays(2), T.Today.AddDays(5), 2, null, T.Audit());
        Assert.True((await modify.Handle(cmd, default)).IsSuccess);
        Assert.Equal(ReservationStatus.Cancelled, _reservations.Items[id].Status);
        Assert.Equal(ReservationStatus.Approved, _reservations.Items[newId].Status);
        Assert.Equal(guest, _reservations.Items[newId].GuestId);
        Assert.Equal(3, _reservations.Items[newId].Nights);
        Assert.Contains(_office.Links, l => l.ReservationId == newId && l.Kind == LinkKind.ModifiedFrom && l.RelatedId == id);

        // Aynı istek tekrarı etkisiz; aynı anahtar farklı içerikle çakışma.
        Assert.True((await modify.Handle(cmd, default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await modify.Handle(cmd with { Adults = 1 }, default)).Error);
        // İptal olmuş kayıt tekrar değiştirilemez.
        Assert.Equal(HotelErrors.ReservationNotModifiable, (await modify.Handle(cmd with { NewReservationId = Guid.NewGuid() }, default)).Error);
    }

    [Fact]
    public async Task Modify_Is_Refused_When_Folio_Has_Entries_Or_No_Room_Is_Free()
    {
        var type = await Type();
        await Room(type, "101");
        var first = await Reserve(type, 1, 2, await Guest());
        var other = await Reserve(type, 5, 2, await Guest());
        var modify = new ModifyReservationHandler(_reservations, _types, _folios, _office, Guard(), Pricer(), _clock, _uow);

        // Başka rezervasyonla çakışan tarihe taşıma: müsaitlik yok, hiçbir şey değişmez.
        var clash = await modify.Handle(new ModifyReservationCommand(T.Tenant, first, Guid.NewGuid(), type, T.Today.AddDays(5), T.Today.AddDays(6), 1, null, T.Audit()), default);
        Assert.Equal(HotelErrors.NoAvailability, clash.Error);

        PayDeposit(other, 50m);
        var blocked = await modify.Handle(new ModifyReservationCommand(T.Tenant, other, Guid.NewGuid(), type, T.Today.AddDays(8), T.Today.AddDays(9), 1, null, T.Audit()), default);
        Assert.Equal(HotelErrors.ReservationHasFolioEntries, blocked.Error);
    }

    [Fact]
    public async Task Modify_Copies_The_Guarantee_To_The_New_Reservation()
    {
        var type = await Type();
        await Room(type, "101");
        var id = await Reserve(type, 1, 2, await Guest());
        await new SetGuaranteeHandler(_reservations, _office, _clock, _uow).Handle(new SetGuaranteeCommand(T.Tenant, id, "Deposit", 80m, T.Audit()), default);
        var newId = Guid.NewGuid();
        var result = await new ModifyReservationHandler(_reservations, _types, _folios, _office, Guard(), Pricer(), _clock, _uow)
            .Handle(new ModifyReservationCommand(T.Tenant, id, newId, type, T.Today.AddDays(1), T.Today.AddDays(4), 1, null, T.Audit()), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(80m, _office.Guarantees[newId].DepositAmount);
        Assert.Equal(GuaranteeKind.Deposit, _office.Guarantees[newId].Kind);
    }

    [Fact]
    public async Task MultiRoom_Creates_All_Or_Nothing_And_Is_Idempotent()
    {
        var type = await Type();
        await Room(type, "101");
        await Room(type, "102");
        var guest = await Guest();
        var handler = new CreateMultiRoomHandler(_reservations, _types, _guests, _office, Guard(), Pricer(), _clock, _uow);
        var group = Guid.NewGuid();
        var lines = new[] { new RoomRequestLine(Guid.NewGuid(), type, 2, null), new RoomRequestLine(Guid.NewGuid(), type, 1, null) };
        var cmd = new CreateMultiRoomCommand(T.Tenant, group, lines, T.Today.AddDays(1), T.Today.AddDays(3), guest, "Deposit", 50m, T.Audit());

        var created = await handler.Handle(cmd, default);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : "");
        Assert.Equal(2, created.Value.Count);
        Assert.All(created.Value, rid => Assert.Equal(group, _office.Links.Single(l => l.ReservationId == rid && l.Kind == LinkKind.MultiRoom).RelatedId));
        Assert.All(created.Value, rid => Assert.Equal(50m, _office.Guarantees[rid].DepositAmount));
        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        Assert.Equal(2, _reservations.Items.Count);

        // Üçüncü oda yok: iki oda daha istenirse hiçbiri açılmaz.
        var tooMany = new CreateMultiRoomCommand(T.Tenant, Guid.NewGuid(), [new(Guid.NewGuid(), type, 1, null), new(Guid.NewGuid(), type, 1, null)], T.Today.AddDays(1), T.Today.AddDays(3), guest, null, 0m, T.Audit());
        Assert.Equal(HotelErrors.NoAvailability, (await handler.Handle(tooMany, default)).Error);
        Assert.Equal(2, _reservations.Items.Count);
        Assert.Equal(HotelErrors.GroupRoomsInvalid, (await handler.Handle(tooMany with { GroupId = Guid.NewGuid(), Rooms = [lines[0]] }, default)).Error);
    }

    // ---- Spec 069: walk-in, oda değişimi, upgrade, çıkış ücreti ----

    [Fact]
    public async Task WalkIn_Creates_A_CheckedIn_Stay_In_One_Step_And_Is_Idempotent()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var guest = await Guest();
        var handler = new WalkInHandler(_reservations, _rooms, _types, _guests, Guard(), Pricer(), _clock, _uow);
        var id = Guid.NewGuid();
        var cmd = new WalkInCommand(T.Tenant, id, room.Id, guest, 2, 2, null, T.Audit());

        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        var stay = _reservations.Items[id];
        Assert.Equal(ReservationStatus.CheckedIn, stay.Status);
        Assert.Equal(room.Id, stay.RoomId);
        Assert.Equal(T.Today.AddDays(2), stay.Departure);
        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await handler.Handle(cmd with { Nights = 3 }, default)).Error);

        // Dolu oda, kirli oda, geçersiz gece, bilinmeyen misafir.
        var dirty = await Room(type, "102", HousekeepingStatus.Dirty);
        Assert.Equal(HotelErrors.RoomOccupied, (await handler.Handle(cmd with { ReservationId = Guid.NewGuid() }, default)).Error);
        Assert.Equal(HotelErrors.RoomNotReady, (await handler.Handle(cmd with { ReservationId = Guid.NewGuid(), RoomId = dirty.Id }, default)).Error);
        var type2 = await Type("DLX");
        var dirty2 = await Room(type2, "201", HousekeepingStatus.Dirty);
        Assert.Equal(HotelErrors.RoomNotReady, (await handler.Handle(cmd with { ReservationId = Guid.NewGuid(), RoomId = dirty2.Id }, default)).Error);
        Assert.Equal(HotelErrors.WalkInInvalid, (await handler.Handle(cmd with { ReservationId = Guid.NewGuid(), Nights = 0 }, default)).Error);
        Assert.Equal(HotelErrors.GuestNotFound, (await handler.Handle(cmd with { ReservationId = Guid.NewGuid(), GuestId = Guid.NewGuid() }, default)).Error);
    }

    [Fact]
    public async Task MoveRoom_Same_Type_Makes_Old_Room_Dirty_And_Rejects_Type_Change_Without_Upgrade()
    {
        var type = await Type();
        var a = await Room(type, "101");
        var b = await Room(type, "102");
        var other = await Type("DLX");
        var deluxe = await Room(other, "201");
        var id = await InHouse(type, a);
        var handler = new MoveRoomHandler(_reservations, _rooms, Access(), _tax, _clock, _uow);

        Assert.Equal(HotelErrors.RoomTypeMismatchForMove, (await handler.Handle(new MoveRoomCommand(T.Tenant, id, deluxe.Id, false, 0m, null, T.Audit()), default)).Error);
        Assert.True((await handler.Handle(new MoveRoomCommand(T.Tenant, id, b.Id, false, 0m, null, T.Audit()), default)).IsSuccess);
        Assert.Equal(b.Id, _reservations.Items[id].RoomId);
        Assert.Equal(HousekeepingStatus.Dirty, _rooms.Items[a.Id].Status);
        // Tekrar istek etkisiz; dolu odaya geçiş reddedilir.
        Assert.True((await handler.Handle(new MoveRoomCommand(T.Tenant, id, b.Id, false, 0m, null, T.Audit()), default)).IsSuccess);
        var c = await Room(type, "103");
        await InHouse(type, c);
        Assert.Equal(HotelErrors.RoomMoveInvalid, (await handler.Handle(new MoveRoomCommand(T.Tenant, id, c.Id, false, 0m, null, T.Audit()), default)).Error);
    }

    [Fact]
    public async Task Upgrade_Moves_To_A_Different_Type_And_Posts_The_Extra_Charge_To_The_Folio_Once()
    {
        var type = await Type();
        var a = await Room(type, "101");
        var same = await Room(type, "102");
        var other = await Type("DLX", 200m);
        var deluxe = await Room(other, "201");
        var id = await InHouse(type, a);
        var handler = new MoveRoomHandler(_reservations, _rooms, Access(), _tax, _clock, _uow);
        var entry = Guid.NewGuid();

        Assert.Equal(HotelErrors.InvalidAmount, (await handler.Handle(new MoveRoomCommand(T.Tenant, id, deluxe.Id, true, 25m, null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.UpgradeSameType, (await handler.Handle(new MoveRoomCommand(T.Tenant, id, same.Id, true, 0m, null, T.Audit()), default)).Error);
        var cmd = new MoveRoomCommand(T.Tenant, id, deluxe.Id, true, 25m, entry, T.Audit());
        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        Assert.Equal(deluxe.Id, _reservations.Items[id].RoomId);
        var folio = _folios.Items[id];
        Assert.Equal(25m, folio.Balance);
        Assert.Single(folio.Entries);
        Assert.Equal("Upgrade farkı", folio.Entries[0].Description);
        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        Assert.Single(_folios.Items[id].Entries);
    }

    [Fact]
    public async Task Departure_Fee_Early_And_Late_Follow_The_Departure_Date_And_Are_Idempotent()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var id = await InHouse(type, room, 2);
        var handler = new PostDepartureFeeHandler(_reservations, Access(), _tax, _clock, _uow);
        var entry = Guid.NewGuid();

        Assert.Equal(HotelErrors.DepartureFeeInvalid, (await handler.Handle(new PostDepartureFeeCommand(T.Tenant, id, Guid.NewGuid(), "Late", 30m, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.DepartureFeeInvalid, (await handler.Handle(new PostDepartureFeeCommand(T.Tenant, id, Guid.NewGuid(), "Other", 30m, T.Audit()), default)).Error);
        var early = new PostDepartureFeeCommand(T.Tenant, id, entry, "Early", 30m, T.Audit());
        Assert.True((await handler.Handle(early, default)).IsSuccess);
        Assert.True((await handler.Handle(early, default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await handler.Handle(early with { Amount = 31m }, default)).Error);
        Assert.Equal(30m, _folios.Items[id].Balance);

        _clock.UtcNow = T.Now.AddDays(2);
        Assert.Equal(HotelErrors.DepartureFeeInvalid, (await handler.Handle(new PostDepartureFeeCommand(T.Tenant, id, Guid.NewGuid(), "Early", 30m, T.Audit()), default)).Error);
        Assert.True((await handler.Handle(new PostDepartureFeeCommand(T.Tenant, id, Guid.NewGuid(), "Late", 20m, T.Audit()), default)).IsSuccess);
        Assert.Equal(50m, _folios.Items[id].Balance);
    }

    // ---- Spec 071: kapı kilidi ----

    [Fact]
    public async Task Keys_Are_Issued_Through_The_Adapter_Capped_At_Four_Cancelled_And_Cancelled_At_CheckOut()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var id = await InHouse(type, room, 2);
        var issue = new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, _uow);
        var keyId = Guid.NewGuid();

        var first = await issue.Handle(new IssueKeyCommand(T.Tenant, id, keyId, T.Audit()), default);
        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : "");
        Assert.True((await issue.Handle(new IssueKeyCommand(T.Tenant, id, keyId, T.Audit()), default)).IsSuccess);
        Assert.Single(_lock.Issued);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await issue.Handle(new IssueKeyCommand(T.Tenant, Guid.NewGuid(), keyId, T.Audit()), default)).Error);
        for (var i = 0; i < 3; i++)
        {
            Assert.True((await issue.Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default)).IsSuccess);
        }

        Assert.Equal(HotelErrors.KeyInvalid, (await issue.Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default)).Error);

        // Tek kart iptali; tekrar iptal etkisiz.
        var cancel = new CancelKeyHandler(_keys, _lock, _clock, _uow);
        Assert.True((await cancel.Handle(new CancelKeyCommand(T.Tenant, keyId, T.Audit()), default)).IsSuccess);
        Assert.True((await cancel.Handle(new CancelKeyCommand(T.Tenant, keyId, T.Audit()), default)).IsSuccess);
        Assert.Single(_lock.Cancelled);
        Assert.Equal(HotelErrors.KeyNotFound, (await cancel.Handle(new CancelKeyCommand(T.Tenant, Guid.NewGuid(), T.Audit()), default)).Error);

        // Çıkışta kalan etkin kartlar iptal olur (bakiye sıfırlanmış).
        _clock.UtcNow = T.Now.AddDays(2);
        var folio = await Access().GetOrOpen(T.Tenant, _reservations.Items[id], T.Audit(), default);
        Assert.True(NightPoster.Post(folio, _reservations.Items[id], T.Today.AddDays(2), T.Audit(), _clock.UtcNow).IsSuccess);
        Assert.True(folio.TakePayment(Guid.NewGuid(), FolioEntryKind.Cash, Money.Of(folio.Balance, "EUR"), false, null, null, null, T.Audit(), _clock.UtcNow).IsSuccess);
        var checkOut = new CheckOutHandler(_reservations, _rooms, Access(), _clock, _uow, new StayKeyCanceller(_keys, _lock));
        var closed = await checkOut.Handle(new CheckOutCommand(T.Tenant, id, T.Audit()), default);
        Assert.True(closed.IsSuccess, closed.IsFailure ? closed.Error.Code : "");
        Assert.All(_keys.Items.Values, k => Assert.Equal(RoomKeyStatus.Cancelled, k.Status));
        Assert.Equal(4, _lock.Cancelled.Count);
    }

    [Fact]
    public async Task Key_Is_Not_Issued_When_The_Device_Refuses_Or_The_Stay_Is_Not_In_House()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var issue = new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, _uow);
        var notIn = await Reserve(type, 5, 1, await Guest());
        Assert.Equal(HotelErrors.KeyInvalid, (await issue.Handle(new IssueKeyCommand(T.Tenant, notIn, Guid.NewGuid(), T.Audit()), default)).Error);

        var id = await InHouse(type, room);
        _lock.Fail = true;
        Assert.Equal(HotelErrors.KeyDeviceFailed, (await issue.Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default)).Error);
        Assert.Empty(_keys.Items);
    }

    [Fact]
    public async Task MoveRoom_Cancels_The_Old_Room_Keys_And_Issues_A_New_Key_For_The_New_Room_Once()
    {
        var type = await Type();
        var a = await Room(type, "101");
        var b = await Room(type, "102");
        var id = await InHouse(type, a);
        var issue = new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, _uow);
        await issue.Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default);
        await issue.Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default);
        var old = _keys.Items.Values.ToList();
        var handler = new MoveRoomHandler(_reservations, _rooms, Access(), _tax, _clock, _uow, new StayKeyReplacer(new StayKeyCanceller(_keys, _lock), _keys, _lock));
        var cmd = new MoveRoomCommand(T.Tenant, id, b.Id, false, 0m, null, T.Audit());

        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        Assert.All(old, k => Assert.Equal(RoomKeyStatus.Cancelled, k.Status));
        var fresh = _keys.Items.Values.Where(k => k.Status == RoomKeyStatus.Active).ToList();
        Assert.Single(fresh);
        Assert.Equal(b.Id, fresh[0].RoomId);
        Assert.True((await handler.Handle(cmd, default)).IsSuccess);
        Assert.Single(_keys.Items.Values, k => k.Status == RoomKeyStatus.Active);

        // Kart hiç yoksa oda değişimi kart basmaz.
        var c = await Room(type, "103");
        var id2 = await InHouse(type, c);
        var d = await Room(type, "104");
        Assert.True((await handler.Handle(new MoveRoomCommand(T.Tenant, id2, d.Id, false, 0m, null, T.Audit()), default)).IsSuccess);
        Assert.DoesNotContain(_keys.Items.Values, k => k.ReservationId == id2);
    }

    private sealed class FailingUnitOfWork : Sgt.Modules.Hotel.Application.Ports.IHotelUnitOfWork
    {
        public Task Commit(CancellationToken ct) => throw new InvalidOperationException("commit failed");
    }

    [Fact]
    public async Task MoveRoom_And_IssueKey_Take_Back_The_New_Device_Card_When_The_Commit_Fails()
    {
        var type = await Type();
        var a = await Room(type, "101");
        var b = await Room(type, "102");
        var id = await InHouse(type, a);
        await new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, _uow).Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default);
        var before = _lock.Issued.Count;
        var failing = new FailingUnitOfWork();

        var move = new MoveRoomHandler(_reservations, _rooms, Access(), _tax, _clock, failing, new StayKeyReplacer(new StayKeyCanceller(_keys, _lock), _keys, _lock));
        await Assert.ThrowsAsync<InvalidOperationException>(() => move.Handle(new MoveRoomCommand(T.Tenant, id, b.Id, false, 0m, null, T.Audit()), default));
        Assert.Equal(before + 1, _lock.Issued.Count);
        Assert.Contains(_lock.Issued[^1], _lock.Cancelled);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, failing).Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default));
        Assert.Contains(_lock.Issued[^1], _lock.Cancelled);
    }

    [Fact]
    public async Task MoveRoom_Does_Not_Touch_The_Device_When_Validation_Fails_Before_Any_Card_Is_Made()
    {
        var type = await Type();
        var a = await Room(type, "101");
        var other = await Type("DLX");
        var deluxe = await Room(other, "201");
        var id = await InHouse(type, a);
        await new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, _uow).Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default);
        var issued = _lock.Issued.Count;
        var move = new MoveRoomHandler(_reservations, _rooms, Access(), _tax, _clock, _uow, new StayKeyReplacer(new StayKeyCanceller(_keys, _lock), _keys, _lock));

        // Upgrade olmadan tip değişimi reddedilir, ücretli ama kimliksiz istek reddedilir: cihaza dokunulmaz, kart etkin kalır.
        Assert.False((await move.Handle(new MoveRoomCommand(T.Tenant, id, deluxe.Id, false, 0m, null, T.Audit()), default)).IsSuccess);
        Assert.False((await move.Handle(new MoveRoomCommand(T.Tenant, id, deluxe.Id, true, 25m, null, T.Audit()), default)).IsSuccess);
        Assert.Equal(issued, _lock.Issued.Count);
        Assert.Empty(_lock.Cancelled);
        Assert.Single(_keys.Items.Values, k => k.Status == RoomKeyStatus.Active);
    }

    [Fact]
    public async Task StayKeyCanceller_Marks_Keys_Cancelled_Even_When_The_Device_Is_Unreachable()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var id = await InHouse(type, room);
        await new IssueKeyHandler(_reservations, _rooms, _keys, _lock, _clock, _uow).Handle(new IssueKeyCommand(T.Tenant, id, Guid.NewGuid(), T.Audit()), default);
        _lock.Fail = true;
        await new StayKeyCanceller(_keys, _lock).CancelAll(T.Tenant, id, T.Audit(), T.Now, default);
        var key = _keys.Items.Values.Single();
        Assert.Equal(RoomKeyStatus.Cancelled, key.Status);
        Assert.Contains(key.PendingChanges, c => c.Kind == "KeyCancelled" && c.Detail.Contains("elle kontrol", StringComparison.Ordinal));
    }

    // ---- Spec 072: grup bloğu ----

    private DefineGroupBlockHandler DefineBlock() => new(_blocks, _types, Guard(), _folios, _clock, _uow);

    [Fact]
    public async Task Block_Holds_Rooms_Until_CutOff_Then_Releases_Them()
    {
        var type = await Type();
        await Room(type, "101");
        await Room(type, "102");
        var block = Guid.NewGuid();
        var defined = await DefineBlock().Handle(
            new DefineGroupBlockCommand(T.Tenant, block, "GRP1", "Konferans", T.Today.AddDays(3), T.Today.AddDays(5), T.Today.AddDays(1), "EUR", [new(type, 2, 80m)], T.Audit()), default);
        Assert.True(defined.IsSuccess, defined.IsFailure ? defined.Error.Code : "");
        Assert.True(_folios.Items.ContainsKey(block));
        Assert.Equal("EUR", _folios.Items[block].Currency);

        // Bloktaki iki oda da tutuluyor: serbest satışta bu tarihlerde oda yok.
        var availability = new AvailabilityHandler(_rooms, _reservations, _blocks, _clock);
        var view = await availability.Handle(new AvailabilityQuery(T.Tenant, type, T.Today.AddDays(3), T.Today.AddDays(5)), default);
        Assert.Equal(0, view.Value.MinFree);
        var sale = await new CreateReservationHandler(_reservations, _types, _guests, Guard(), Pricer(), _clock, _uow)
            .Handle(new CreateReservationCommand(T.Tenant, Guid.NewGuid(), type, T.Today.AddDays(3), T.Today.AddDays(5), 1, null, T.Audit()), default);
        Assert.Equal(HotelErrors.NoAvailability, sale.Error);

        // Aynı blok kimliği tekrar: etkisiz; farklı içerik: çakışma. Yetersiz oda: reddedilir.
        Assert.True((await DefineBlock().Handle(new DefineGroupBlockCommand(T.Tenant, block, "GRP1", "Konferans", T.Today.AddDays(3), T.Today.AddDays(5), T.Today.AddDays(1), "EUR", [new(type, 2, 80m)], T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await DefineBlock().Handle(new DefineGroupBlockCommand(T.Tenant, block, "GRP1", "Konferans", T.Today.AddDays(3), T.Today.AddDays(5), T.Today.AddDays(1), "EUR", [new(type, 1, 80m)], T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.NoAvailability, (await DefineBlock().Handle(new DefineGroupBlockCommand(T.Tenant, Guid.NewGuid(), "GRP2", "Diğer", T.Today.AddDays(3), T.Today.AddDays(5), T.Today.AddDays(1), "EUR", [new(type, 1, 80m)], T.Audit()), default)).Error);

        // Kesinti tarihi geçince kalan odalar serbest kalır.
        _clock.UtcNow = T.Now.AddDays(2);
        Assert.Equal(2, (await availability.Handle(new AvailabilityQuery(T.Tenant, type, T.Today.AddDays(3), T.Today.AddDays(5)), default)).Value.MinFree);
    }

    [Fact]
    public async Task Block_Definition_Is_Validated()
    {
        var type = await Type();
        await Room(type, "101");
        var define = DefineBlock();
        DefineGroupBlockCommand Cmd(string code = "G1", int cutOff = 1, int rooms = 1, decimal rate = 50m, string currency = "EUR", int nights = 2) =>
            new(T.Tenant, Guid.NewGuid(), code, "Grup", T.Today.AddDays(3), T.Today.AddDays(3 + nights), T.Today.AddDays(cutOff), currency, [new(type, rooms, rate)], T.Audit());

        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(cutOff: 4), default)).Error);
        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(cutOff: -1), default)).Error);
        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(rooms: 0), default)).Error);
        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(rate: 0m), default)).Error);
        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(currency: "USD"), default)).Error);
        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(code: "-x"), default)).Error);
        Assert.Equal(HotelErrors.BlockInvalid, (await define.Handle(Cmd(nights: 0), default)).Error);
        Assert.Equal(HotelErrors.RoomTypeNotFound, (await define.Handle(Cmd() with { Lines = [new(Guid.NewGuid(), 1, 50m)] }, default)).Error);
    }

    [Fact]
    public async Task Pickup_Uses_Block_Rate_Quota_And_Transfers_Charges_To_The_Master_Folio()
    {
        var type = await Type();
        await Room(type, "101");
        await Room(type, "102");
        var block = Guid.NewGuid();
        await DefineBlock().Handle(new DefineGroupBlockCommand(T.Tenant, block, "GRP1", "Konferans", T.Today.AddDays(3), T.Today.AddDays(5), T.Today.AddDays(1), "EUR", [new(type, 1, 80m)], T.Audit()), default);
        var pickup = new PickupBlockRoomHandler(_blocks, _reservations, _types, _guests, _office, Guard(), _clock, _uow);
        var r1 = Guid.NewGuid();

        var picked = await pickup.Handle(new PickupBlockRoomCommand(T.Tenant, block, r1, type, 2, null, T.Audit()), default);
        Assert.True(picked.IsSuccess, picked.IsFailure ? picked.Error.Code : "");
        Assert.Equal(160m, _reservations.Items[r1].TotalAmount);
        Assert.Equal(80m, _reservations.Items[r1].NightlyRate.Amount);
        Assert.Contains(_office.Links, l => l.ReservationId == r1 && l.Kind == LinkKind.Block && l.RelatedId == block);
        Assert.True((await pickup.Handle(new PickupBlockRoomCommand(T.Tenant, block, r1, type, 2, null, T.Audit()), default)).IsSuccess);

        // Kota doldu (1 oda); bloğun dışındaki serbest satış ise kalan ikinci odayı alabilir.
        Assert.Equal(HotelErrors.BlockLineFull, (await pickup.Handle(new PickupBlockRoomCommand(T.Tenant, block, Guid.NewGuid(), type, 2, null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.BlockLineFull, (await pickup.Handle(new PickupBlockRoomCommand(T.Tenant, block, Guid.NewGuid(), Guid.NewGuid(), 2, null, T.Audit()), default)).Error);
        var sale = await new CreateReservationHandler(_reservations, _types, _guests, Guard(), Pricer(), _clock, _uow)
            .Handle(new CreateReservationCommand(T.Tenant, Guid.NewGuid(), type, T.Today.AddDays(3), T.Today.AddDays(5), 1, null, T.Audit()), default);
        Assert.True(sale.IsSuccess);

        // Üyenin masrafı ana folioya aktarılır.
        var memberFolio = Folio.Open(r1, T.Tenant, "EUR", T.Audit(), T.Now);
        _folios.Add(memberFolio);
        var charge = memberFolio.PostCharge(Guid.NewGuid(), FolioEntryKind.Spa, Money.Of(40m, "EUR"), 10m, "Masaj", null, null, null, null, T.Audit(), T.Now).Value;
        var transfer = new TransferToGroupMasterHandler(_blocks, _office, _folios, new TransferChargeHandler(_folios, _clock, _uow));
        var transferId = Guid.NewGuid();
        Assert.True((await transfer.Handle(new TransferToGroupMasterCommand(T.Tenant, block, r1, charge.Id, transferId, null, T.Audit()), default)).IsSuccess);
        Assert.Equal(0m, memberFolio.Balance);
        Assert.Equal(40m, _folios.Items[block].Balance);
        Assert.Equal(HotelErrors.NotInBlock, (await transfer.Handle(new TransferToGroupMasterCommand(T.Tenant, block, sale.Value, charge.Id, Guid.NewGuid(), null, T.Audit()), default)).Error);

        // Güvenlik: bilinmeyen blok, başka bloğun rotası ve başka rezervasyonun folio kimliği reddedilir.
        Assert.Equal(HotelErrors.BlockNotFound, (await transfer.Handle(new TransferToGroupMasterCommand(T.Tenant, Guid.NewGuid(), r1, charge.Id, Guid.NewGuid(), null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.FolioNotFound, (await transfer.Handle(new TransferToGroupMasterCommand(T.Tenant, block, r1, charge.Id, Guid.NewGuid(), Guid.NewGuid(), T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.FolioNotFound, (await transfer.Handle(new TransferToGroupMasterCommand(T.Tenant, block, r1, charge.Id, Guid.NewGuid(), block, T.Audit()), default)).Error);

        // Ana folio tahsilatı: bakiyeyi aşamaz; tekrar istek etkisiz.
        var pay = new TakeGroupPaymentHandler(_blocks, _folios, _clock, _uow);
        var paymentId = Guid.NewGuid();
        Assert.Equal(HotelErrors.BlockNotFound, (await pay.Handle(new TakeGroupPaymentCommand(T.Tenant, Guid.NewGuid(), Guid.NewGuid(), "Cash", 1m, false, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.OverPayment, (await pay.Handle(new TakeGroupPaymentCommand(T.Tenant, block, Guid.NewGuid(), "Cash", 41m, false, T.Audit()), default)).Error);
        Assert.True((await pay.Handle(new TakeGroupPaymentCommand(T.Tenant, block, paymentId, "Cash", 40m, false, T.Audit()), default)).IsSuccess);
        Assert.True((await pay.Handle(new TakeGroupPaymentCommand(T.Tenant, block, paymentId, "Cash", 40m, false, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await pay.Handle(new TakeGroupPaymentCommand(T.Tenant, block, paymentId, "Cash", 39m, false, T.Audit()), default)).Error);
        Assert.Equal(0m, _folios.Items[block].Balance);
    }

    [Fact]
    public async Task Block_Pickup_Is_Refused_After_CutOff_And_Close_Requires_No_Active_Members()
    {
        var type = await Type();
        await Room(type, "101");
        var block = Guid.NewGuid();
        await DefineBlock().Handle(new DefineGroupBlockCommand(T.Tenant, block, "GRP1", "Konferans", T.Today.AddDays(3), T.Today.AddDays(5), T.Today.AddDays(1), "EUR", [new(type, 1, 80m)], T.Audit()), default);
        var pickup = new PickupBlockRoomHandler(_blocks, _reservations, _types, _guests, _office, Guard(), _clock, _uow);
        var member = Guid.NewGuid();
        Assert.True((await pickup.Handle(new PickupBlockRoomCommand(T.Tenant, block, member, type, 1, null, T.Audit()), default)).IsSuccess);

        var close = new CloseGroupBlockHandler(_blocks, _folios, _clock, _uow);
        Assert.Equal(HotelErrors.BlockNotActive, (await close.Handle(new CloseGroupBlockCommand(T.Tenant, block, true, T.Audit()), default)).Error);
        _reservations.Items[member].Cancel(T.Audit(), T.Now);
        Assert.True((await close.Handle(new CloseGroupBlockCommand(T.Tenant, block, true, T.Audit()), default)).IsSuccess);
        Assert.Equal(GroupBlockStatus.Cancelled, _blocks.Items[block].Status);
        Assert.False(_folios.Items[block].IsOpen);
        Assert.True((await close.Handle(new CloseGroupBlockCommand(T.Tenant, block, true, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.BlockNotActive, (await pickup.Handle(new PickupBlockRoomCommand(T.Tenant, block, Guid.NewGuid(), type, 1, null, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.BlockNotFound, (await close.Handle(new CloseGroupBlockCommand(T.Tenant, Guid.NewGuid(), false, T.Audit()), default)).Error);
    }

    // ---- Spec 073: paket fiyat ----

    [Fact]
    public async Task Package_Posts_Room_And_Components_Per_Night_And_Is_Validated()
    {
        var type = await Type();
        var room = await Room(type, "101");
        var define = new DefinePackageHandler(_packages, _types, _clock, _uow);
        var packageId = Guid.NewGuid();
        List<PackageComponentInput> components = [new("FoodBeverage", "Kahvaltı", 20m, 0m), new("Spa", "Spa girişi", 10m, 10m)];
        var defined = await define.Handle(new DefinePackageCommand(T.Tenant, packageId, "BB", "Oda + kahvaltı", type, 100m, components, T.Audit()), default);
        Assert.True(defined.IsSuccess, defined.IsFailure ? defined.Error.Code : "");
        Assert.Equal(130m, _packages.Items[packageId].TotalPerNight);
        Assert.True((await define.Handle(new DefinePackageCommand(T.Tenant, packageId, "BB", "Oda + kahvaltı", type, 100m, components, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await define.Handle(new DefinePackageCommand(T.Tenant, packageId, "BB", "Oda + kahvaltı", type, 101m, components, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.CodeTaken, (await define.Handle(new DefinePackageCommand(T.Tenant, Guid.NewGuid(), "BB", "x", type, 100m, components, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.PackageInvalid, (await define.Handle(new DefinePackageCommand(T.Tenant, Guid.NewGuid(), "P2", "x", type, 100m, [new("RoomCharge", "Oda", 5m, 0m)], T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.PackageInvalid, (await define.Handle(new DefinePackageCommand(T.Tenant, Guid.NewGuid(), "P3", "x", type, 0m, [], T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.PackageInvalid, (await define.Handle(new DefinePackageCommand(T.Tenant, Guid.NewGuid(), "P4", "x", type, 10m, [new("Spa", "", 5m, 0m)], T.Audit()), default)).Error);

        var reserve = new CreatePackageReservationHandler(_reservations, _types, _packages, _guests, _office, Guard(), _clock, _uow);
        var rid = Guid.NewGuid();
        var guest = await Guest();
        var created = await reserve.Handle(new CreatePackageReservationCommand(T.Tenant, rid, packageId, T.Today, T.Today.AddDays(2), 2, guest, T.Audit()), default);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : "");
        Assert.Equal(200m, _reservations.Items[rid].TotalAmount);
        Assert.True((await reserve.Handle(new CreatePackageReservationCommand(T.Tenant, rid, packageId, T.Today, T.Today.AddDays(2), 2, guest, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await reserve.Handle(new CreatePackageReservationCommand(T.Tenant, rid, packageId, T.Today, T.Today.AddDays(3), 2, guest, T.Audit()), default)).Error);

        // Giriş + gece yazımı: her gece oda + 2 bileşen; ikinci çalıştırma çift yazmaz.
        Assert.True((await new CheckInHandler(_reservations, _rooms, _clock, _uow).Handle(new CheckInCommand(T.Tenant, rid, room.Id, T.Audit()), default)).IsSuccess);
        _clock.UtcNow = T.Now.AddDays(1);
        var posting = new PostNightsHandler(_reservations, Access(), _clock, _uow, new PackageNightSupplier(_packages));
        Assert.Equal(2, (await posting.Handle(new PostNightsCommand(T.Tenant, rid, T.Audit()), default)).Value);
        var folio = _folios.Items[rid];
        Assert.Equal(6, folio.Entries.Count);
        Assert.Equal(260m, folio.Balance);
        Assert.Equal(2, folio.Entries.Count(e => e.Kind == FolioEntryKind.FoodBeverage));
        Assert.Equal(0, (await posting.Handle(new PostNightsCommand(T.Tenant, rid, T.Audit()), default)).Value);
        Assert.Equal(6, _folios.Items[rid].Entries.Count);

        // Pasif paketle rezervasyon alınmaz.
        await new DeactivatePackageHandler(_packages, _clock, _uow).Handle(new DeactivatePackageCommand(T.Tenant, packageId, T.Audit()), default);
        Assert.Equal(HotelErrors.PackageInactive, (await reserve.Handle(new CreatePackageReservationCommand(T.Tenant, Guid.NewGuid(), packageId, T.Today.AddDays(5), T.Today.AddDays(6), 1, guest, T.Audit()), default)).Error);
    }

    // ---- Spec 074: kat hizmetleri görevleri ----

    [Fact]
    public async Task Tasks_Are_Assigned_Progress_Forward_Only_And_Feed_The_Room_Status_Report()
    {
        var type = await Type();
        var room = await Room(type, "101", HousekeepingStatus.Dirty);
        var occupied = await Room(type, "102");
        await InHouse(type, occupied);
        var staff = Guid.NewGuid();
        var assign = new AssignTaskHandler(_tasks, _rooms, _clock, _uow);
        var taskId = Guid.NewGuid();
        var cmd = new AssignTaskCommand(T.Tenant, taskId, room.Id, staff, "Cleaning", " ikinci kat ", T.Audit());

        Assert.True((await assign.Handle(cmd, default)).IsSuccess);
        Assert.True((await assign.Handle(cmd, default)).IsSuccess);
        Assert.Single(_tasks.Items);
        Assert.Equal(HotelErrors.DuplicateRequestMismatch, (await assign.Handle(cmd with { AssignedTo = Guid.NewGuid() }, default)).Error);
        Assert.Equal(HotelErrors.TaskInvalid, (await assign.Handle(cmd with { TaskId = Guid.NewGuid(), Kind = "Fly" }, default)).Error);
        Assert.Equal(HotelErrors.TaskInvalid, (await assign.Handle(cmd with { TaskId = Guid.NewGuid(), Note = new string('x', 201) }, default)).Error);
        Assert.Equal(HotelErrors.RoomNotFound, (await assign.Handle(cmd with { TaskId = Guid.NewGuid(), RoomId = Guid.NewGuid() }, default)).Error);

        var report = new RoomStatusHandler(_rooms, new FakeBoard(_reservations), _tasks, _clock);
        var before = await report.Handle(new RoomStatusQuery(T.Tenant, null), default);
        Assert.Equal(2, before.Total);
        Assert.Equal(1, before.Occupied);
        Assert.Equal(1, before.Vacant);
        Assert.Equal(1, before.Dirty);
        Assert.Equal(1, before.Rooms.Single(r => r.Number == "101").OpenTasks);
        Assert.Equal("Occupied", before.Rooms.Single(r => r.Number == "102").Occupancy);

        var move = new TaskTransitionHandler(_tasks, _clock, _uow);
        Assert.True((await move.Handle(new TaskTransitionCommand(T.Tenant, taskId, TaskAction.Start, T.Audit()), default)).IsSuccess);
        Assert.True((await move.Handle(new TaskTransitionCommand(T.Tenant, taskId, TaskAction.Start, T.Audit()), default)).IsSuccess);
        Assert.True((await move.Handle(new TaskTransitionCommand(T.Tenant, taskId, TaskAction.Complete, T.Audit()), default)).IsSuccess);
        Assert.True((await move.Handle(new TaskTransitionCommand(T.Tenant, taskId, TaskAction.Complete, T.Audit()), default)).IsSuccess);
        Assert.Equal(HotelErrors.TaskTransitionInvalid, (await move.Handle(new TaskTransitionCommand(T.Tenant, taskId, TaskAction.Cancel, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.TaskTransitionInvalid, (await move.Handle(new TaskTransitionCommand(T.Tenant, taskId, TaskAction.Start, T.Audit()), default)).Error);
        Assert.Equal(HotelErrors.TaskNotFound, (await move.Handle(new TaskTransitionCommand(T.Tenant, Guid.NewGuid(), TaskAction.Start, T.Audit()), default)).Error);
        Assert.Equal(0, (await report.Handle(new RoomStatusQuery(T.Tenant, null), default)).Rooms.Single(r => r.Number == "101").OpenTasks);

        var page = await new ListTasksHandler(_tasks).Handle(new ListTasksQuery(T.Tenant, "Done", staff, null, null, null, 10), default);
        Assert.Single(page.Items);
        Assert.Equal("ikinci kat", page.Items[0].Note);
    }

    [Fact]
    public async Task Room_Status_Marks_Due_Out_Stays()
    {
        var type = await Type();
        var room = await Room(type, "101");
        await InHouse(type, room, 1);
        _clock.UtcNow = T.Now.AddDays(1);
        var report = await new RoomStatusHandler(_rooms, new FakeBoard(_reservations), _tasks, _clock).Handle(new RoomStatusQuery(T.Tenant, null), default);
        Assert.True(report.Rooms.Single().DueOut);
    }
}
