using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Setup;

namespace Sgt.DemoData.Steps;

/// <summary>
/// S Vista kurulumu ve oda temizliği. Oda tipleri ve odalar kurulumda (<see cref="DemoRun.RoomTypes"/>, <see cref="DemoRun.Rooms"/>)
/// yazılır; günlük temizlik her gün ayrı zamanda <see cref="Clean"/> ile işlenir.
/// </summary>
public sealed class HotelDesk(DemoCommands commands)
{
    private static readonly (string Code, string Name, int Occupancy, decimal Rate)[] Types =
    [
        ("STD", "Standart Oda", 2, 3_200m), ("DLX", "Deluxe Oda", 3, 4_800m), ("STE", "Suit", 4, 8_500m),
    ];

    /// <summary>Konaklama odaları (<see cref="DemoRun.Rooms"/> dizinleri): kurulumda hazırlanır, bugünkü misafirler bunlara yerleşir.</summary>
    public static readonly int[] GuestRoomIndexes = [0, 6, 11];

    /// <summary>Son yedi gün her biri farklı bir oda temizler (konaklama odaları hariç); günün sırası bu dizinden alınır.</summary>
    public static readonly int[] HousekeepingRoomIndexes = [1, 2, 3, 4, 5, 7, 8, 9, 10];

    public async Task DefineRooms(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        foreach (var (code, name, occupancy, rate) in Types)
        {
            run.RoomTypes.Add(await commands.Ask<ICommandHandler<DefineRoomTypeCommand, Guid>, Guid>(
                "oda tipi", h => h.Handle(new DefineRoomTypeCommand(run.Tenant, run.NextGuid(), code, name, occupancy, "TRY", rate, 10m, run.Audit(DemoUsers.CasinoManager.Id)), ct)));
        }

        for (var i = 0; i < 12; i++)
        {
            var floor = (i / 4) + 1;
            var number = string.Create(CultureInfo.InvariantCulture, $"{floor}{(i % 4) + 1:D2}");
            var id = run.NextGuid();
            run.Rooms.Add(id);
            var type = run.RoomTypes[i < 6 ? 0 : i < 10 ? 1 : 2];
            await commands.Ask<ICommandHandler<DefineRoomCommand, Guid>, Guid>(
                "oda", h => h.Handle(new DefineRoomCommand(run.Tenant, id, number, floor, type, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        }
    }

    /// <summary>Konaklama için hazır oda: başlat, bitir (kat görevlisi), denetle (farklı kullanıcı).</summary>
    public async Task Ready(DemoRun run, Guid room, CancellationToken ct)
    {
        await Clean(run, room, HousekeepingAction.Start, DemoUsers.Cashier, ct);
        await Clean(run, room, HousekeepingAction.Finish, DemoUsers.Cashier, ct);
        await Clean(run, room, HousekeepingAction.Inspect, DemoUsers.CasinoManager, ct);
    }

    /// <summary>Temizlik adımı: tek bir işlem (başlat / bitir / denetle) bir odada.</summary>
    public Task Clean(DemoRun run, Guid room, HousekeepingAction action, DemoUser user, CancellationToken ct) =>
        commands.Do<ICommandHandler<HousekeepingCommand>>("temizlik", h => h.Handle(new HousekeepingCommand(run.Tenant, room, action, run.Audit(user.Id)), ct));
}
