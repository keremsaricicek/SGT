using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.DirectComps;

namespace Sgt.DemoData.Steps;

/// <summary>F&amp;B: menü ve bugünün adisyonları (nakit; bir oyuncuya comp ile). Oyuncular casino ile aynı kişilerdir.</summary>
public sealed class FoodBeverageSeeder(FoodBeverageDesk desk, DemoCommands commands, DemoOutbox outbox) : IDemoStep
{
    public int Order => 75;

    public string Name => "F&B menü ve adisyonlar";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        // Menü ve satış yerleri kurulumda (OperationsSetupSeeder) yazılır; burada yalnız bugünün adisyonları.
        var players = run.Players.Where(p => !p.IsRestricted).ToList();
        for (var i = 0; i < 8; i++)
        {
            var restaurant = i % 3 == 0;
            await desk.Sell(run, restaurant ? $"Masa {i + 1}" : $"Bar {i + 1}", players[(i + 5) % players.Count].Id, "Cash", null, restaurant, ct);
        }

        // Yemek comp'u: host verir, müdür onaylar (varsa), sonra adisyon comp ile kapanır.
        var guest = players[^1];
        var compId = run.NextGuid();
        await commands.Ask<ICommandHandler<GiveDirectCompCommand, Guid>, Guid>(
            "yemek comp", h => h.Handle(new GiveDirectCompCommand(run.Tenant, compId, guest.Id, "Food", "TRY", 9_000m, "Restoran ikramı (demo)", run.Audit(DemoUsers.Host.Id)), ct));
        await commands.Do<ICommandHandler<DecideDirectCompCommand>>("comp onayı", h => h.Handle(new DecideDirectCompCommand(run.Tenant, compId, true, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await outbox.DrainAll(ct);
        await desk.Sell(run, "Masa 9", guest.Id, "Comp", null, true, ct);
    }
}
