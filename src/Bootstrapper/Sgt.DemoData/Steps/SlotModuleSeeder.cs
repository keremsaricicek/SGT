using System.Globalization;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Machines;
using Sgt.Modules.Slot.Application.Meters;

namespace Sgt.DemoData.Steps;

/// <summary>
/// S Slot envanteri ve geçmiş sayaçları. Makineler casino tarafındakilerle aynı varlık numarasını taşır; okumalar
/// casino için zaten yazıldığından <c>PublishToCasino=false</c> ile aktarılır (aynı sayaç iki kez sayılmaz).
/// </summary>
public sealed class SlotModuleSeeder(DemoCommands commands) : IDemoStep
{
    private const decimal TheoreticalHold = 8m;

    public int Order => 65;

    public string Name => "S Slot makineleri ve sayaçlar";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        foreach (var slot in run.Slots)
        {
            var command = new DefineMachineCommand(
                run.Tenant, slot.AssetNumber, slot.Area, slot.Brand, slot.Model, slot.Denomination, slot.Currency, TheoreticalHold, run.Audit(DemoUsers.SlotManager.Id));
            await commands.Ask<ICommandHandler<DefineMachineCommand, Guid>, Guid>("S Slot makinesi", h => h.Handle(command, ct));
        }

        var csv = new StringBuilder("asset_number,read_at,coin_in,coin_out,jackpot,games_played,reference\n");
        foreach (var reading in run.Slots.SelectMany(s => s.Readings.Select(r => (Slot: s, Reading: r))))
        {
            var r = reading.Reading;
            csv.Append(CultureInfo.InvariantCulture, $"{reading.Slot.AssetNumber},{r.At:O},{r.CoinIn},{r.CoinOut},{r.Jackpot},{r.GamesPlayed},DEMO-SLOT|{reading.Slot.AssetNumber}|{r.At:yyyyMMdd}\n");
        }

        var report = await commands.Ask<ICommandHandler<ImportReadingsCommand, ImportReport>, ImportReport>(
            "S Slot okumaları", h => h.Handle(new ImportReadingsCommand(run.Tenant, csv.ToString(), run.Audit(DemoUsers.SlotManager.Id), PublishToCasino: false), ct));
        if (report.Errors.Count > 0)
        {
            throw new DemoSeedException($"S Slot okumaları yazılamadı: {report.Errors[0].Code} (satır {report.Errors[0].Line}) {report.Errors[0].Message}");
        }
    }
}
