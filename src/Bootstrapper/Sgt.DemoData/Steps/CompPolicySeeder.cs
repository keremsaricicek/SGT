using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.DirectComps;

namespace Sgt.DemoData.Steps;

/// <summary>Tesis comp ayarı (tek işlem tavanı, onay eşiği, günlük limit): öneri ve dört göz onayı. Değerler demo içindir.</summary>
public sealed class CompPolicySeeder(DemoCommands commands) : IDemoStep
{
    public int Order => 54;

    public string Name => "Comp ayarı";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var id = await commands.Ask<ICommandHandler<ProposeCompPolicyCommand, Guid>, Guid>(
            "comp ayarı", h => h.Handle(new ProposeCompPolicyCommand(run.Tenant, run.NextGuid(), 10_000m, 2_000m, 50_000m, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await commands.Do<ICommandHandler<DecideCompPolicyCommand>>(
            "comp ayarı onayı", h => h.Handle(new DecideCompPolicyCommand(run.Tenant, id, true, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
    }
}
