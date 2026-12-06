using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Casino;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Setup;
using Sgt.Modules.Loyalty.Application.DirectComps;

namespace Sgt.DemoData.Steps;

/// <summary>
/// S Vista: oda tipleri, 12 oda, misafirler (oyuncularla aynı kişiler, belge eşleşmesiyle bağlı) ve konaklamalar.
/// Casino host'u bir oyuncu için oda comp'u verir ve rezervasyon ister; müdür onaylar; giriş, gece ücreti, F&amp;B oda hesabı ve comp ödemesi folioya işler.
/// </summary>
public sealed class HotelSeeder(DemoCommands commands, FoodBeverageDesk fb, DemoOutbox outbox) : IDemoStep
{
    private static readonly (string Code, string Name, int Occupancy, decimal Rate)[] Types =
    [
        ("STD", "Standart Oda", 2, 3_200m), ("DLX", "Deluxe Oda", 3, 4_800m), ("STE", "Suit", 4, 8_500m),
    ];

    public int Order => 80;

    public string Name => "S Vista oteli";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var typeIds = new List<Guid>();
        foreach (var (code, name, occupancy, rate) in Types)
        {
            typeIds.Add(await commands.Ask<ICommandHandler<DefineRoomTypeCommand, Guid>, Guid>(
                "oda tipi", h => h.Handle(new DefineRoomTypeCommand(run.Tenant, run.NextGuid(), code, name, occupancy, "TRY", rate, 10m, run.Audit(DemoUsers.CasinoManager.Id)), ct)));
        }

        var rooms = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            var floor = (i / 4) + 1;
            var number = string.Create(CultureInfo.InvariantCulture, $"{floor}{(i % 4) + 1:D2}");
            var id = run.NextGuid();
            rooms.Add(id);
            await commands.Ask<ICommandHandler<DefineRoomCommand, Guid>, Guid>(
                "oda", h => h.Handle(new DefineRoomCommand(run.Tenant, id, number, floor, typeIds[i < 6 ? 0 : i < 10 ? 1 : 2], run.Audit(DemoUsers.CasinoManager.Id)), ct));
        }

        // Temizlik: başlat, bitir (kat görevlisi), denetle (farklı kullanıcı).
        foreach (var room in rooms)
        {
            foreach (var (action, user) in new[] { (HousekeepingAction.Start, DemoUsers.Cashier), (HousekeepingAction.Finish, DemoUsers.Cashier), (HousekeepingAction.Inspect, DemoUsers.CasinoManager) })
            {
                await commands.Do<ICommandHandler<HousekeepingCommand>>("temizlik", h => h.Handle(new HousekeepingCommand(run.Tenant, room, action, run.Audit(user.Id)), ct));
            }
        }

        var players = run.Players.Where(p => !p.IsRestricted).Skip(1).Take(5).ToList();
        var guests = new List<Guid>();
        foreach (var p in players)
        {
            var id = run.NextGuid();
            guests.Add(id);
            await commands.Ask<ICommandHandler<RegisterGuestCommand, Guid>, Guid>(
                "misafir", h => h.Handle(new RegisterGuestCommand(run.Tenant, id, p.FirstName, p.LastName, p.Nationality, p.BirthDate, p.DocumentType, p.DocumentNumber, p.Phone, run.Audit(DemoUsers.Host.Id)), ct));
        }

        // Birinci oyuncu: casino kaynaklı konaklama ve oda comp'u (üç oyuncu daha resepsiyon konukları).
        await commands.Do<ICommandHandler<LinkGuestPlayerCommand>>(
            "misafir-oyuncu bağı", h => h.Handle(new LinkGuestPlayerCommand(run.Tenant, guests[0], players[0].Id, run.Audit(DemoUsers.Host.Id)), ct));
        var compId = run.NextGuid();
        await commands.Ask<ICommandHandler<GiveDirectCompCommand, Guid>, Guid>(
            "oda comp", h => h.Handle(new GiveDirectCompCommand(run.Tenant, compId, players[0].Id, "Room", "TRY", 6_000m, "Oda ikramı (demo)", run.Audit(DemoUsers.Host.Id)), ct));
        await commands.Try<ICommandHandler<DecideDirectCompCommand>>(h => h.Handle(new DecideDirectCompCommand(run.Tenant, compId, true, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await outbox.DrainAll(ct);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(run.Clock.UtcNow, BusinessCalendar.TimeZone).DateTime);
        var casinoStay = await CasinoStay(run, typeIds[1], today, players[0].Id, guests[0], rooms[6], ct);

        // Resepsiyon konukları: ikisi odada, biri yarın gelecek.
        for (var i = 1; i <= 3; i++)
        {
            var arrival = i == 3 ? today.AddDays(1) : today;
            var reservation = run.NextGuid();
            await commands.Ask<ICommandHandler<CreateReservationCommand, Guid>, Guid>(
                "rezervasyon", h => h.Handle(new CreateReservationCommand(run.Tenant, reservation, typeIds[i == 2 ? 2 : 0], arrival, arrival.AddDays(2 + i), 2, guests[i], run.Audit(DemoUsers.Cashier.Id)), ct));
            if (i < 3)
            {
                await commands.Do<ICommandHandler<CheckInCommand>>("giriş", h => h.Handle(new CheckInCommand(run.Tenant, reservation, rooms[i == 2 ? 11 : i - 1], run.Audit(DemoUsers.Cashier.Id)), ct));
                await commands.Ask<ICommandHandler<PostNightsCommand, int>, int>("gece ücreti", h => h.Handle(new PostNightsCommand(run.Tenant, reservation, run.Audit(DemoUsers.Cashier.Id)), ct));
            }
        }

        // Bekleyen casino talebi (onay ekranı için).
        await commands.Ask<ICommandHandler<RequestCasinoReservationCommand, Guid>, Guid>(
            "casino rezervasyon talebi",
            h => h.Handle(new RequestCasinoReservationCommand(run.Tenant, run.NextGuid(), typeIds[2], today.AddDays(5), today.AddDays(7), 2, players[4].Id, "CasinoHost", run.Audit(DemoUsers.Host.Id)), ct));

        // F&B oda hesabı: oyuncunun adisyonu odasının folyosuna yazılır.
        await fb.Sell(run, "Masa 12", players[0].Id, "RoomCharge", "203", true, ct);
        await outbox.DrainAll(ct);
        _ = casinoStay;
    }

    private async Task<Guid> CasinoStay(DemoRun run, Guid roomType, DateOnly today, Guid player, Guid guest, Guid room, CancellationToken ct)
    {
        var id = run.NextGuid();
        await commands.Ask<ICommandHandler<RequestCasinoReservationCommand, Guid>, Guid>(
            "casino rezervasyonu", h => h.Handle(new RequestCasinoReservationCommand(run.Tenant, id, roomType, today, today.AddDays(3), 2, player, "CasinoHost", run.Audit(DemoUsers.Host.Id)), ct));
        await commands.Do<ICommandHandler<DecideReservationCommand>>("rezervasyon onayı", h => h.Handle(new DecideReservationCommand(run.Tenant, id, true, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await commands.Do<ICommandHandler<AssignGuestCommand>>("misafir atama", h => h.Handle(new AssignGuestCommand(run.Tenant, id, guest, run.Audit(DemoUsers.Host.Id)), ct));
        await commands.Do<ICommandHandler<CheckInCommand>>("giriş", h => h.Handle(new CheckInCommand(run.Tenant, id, room, run.Audit(DemoUsers.Cashier.Id)), ct));
        await commands.Ask<ICommandHandler<PostNightsCommand, int>, int>("gece ücreti", h => h.Handle(new PostNightsCommand(run.Tenant, id, run.Audit(DemoUsers.Cashier.Id)), ct));
        await commands.Ask<ICommandHandler<TakePaymentCommand, PaymentResult>, PaymentResult>(
            "comp ödemesi", h => h.Handle(new TakePaymentCommand(run.Tenant, id, run.NextGuid(), "Comp", 4_800m, null, false, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        return id;
    }
}
