namespace Sgt.DemoData.Steps;

/// <summary>
/// F&amp;B menüsü, S Vista oda tipleri/odaları ve İK personeli kurulumda (saat sabah) yazılır. Böylece günlük hareket
/// (<see cref="DaySimulator"/>) son yedi günün F&amp;B, temizlik ve vardiya kayıtlarını bu tanımlara bağlayabilir.
/// </summary>
public sealed class OperationsSetupSeeder(FoodBeverageDesk fb, HotelDesk hotel, StaffDesk staff) : IDemoStep
{
    public int Order => 58;

    public string Name => "F&B, otel ve personel kurulumu";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        await fb.Define(run, ct);
        await hotel.DefineRooms(run, ct);
        await staff.Hire(run, ct);
    }
}
