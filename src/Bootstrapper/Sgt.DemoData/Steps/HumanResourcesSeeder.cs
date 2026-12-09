using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Payroll;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>
/// İK (S Plus) bordrosu: oran önerisi ve onayı, geçen ayın bordrosu (öneri, onay, ödeme). Personel kurulumda
/// (<see cref="StaffDesk"/>) işe alınır. Vergi/SGK oranları yalnızca demo yer tutucusudur (gerçek oranlar sahibin kararıdır);
/// dört göz: öneren ve onaylayan farklıdır.
/// </summary>
public sealed class HumanResourcesSeeder(DemoCommands commands) : IDemoStep
{
    public int Order => 90;

    public string Name => "İK ve bordro";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var ratesId = run.NextGuid();
        var rates = new RatesData(1.5m, 10m, 8m, 12m, 225m, false, 50m);
        await commands.Ask<ICommandHandler<ProposePayrollRatesCommand, Guid>, Guid>(
            "bordro oranları", h => h.Handle(new ProposePayrollRatesCommand(run.Tenant, ratesId, rates, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await commands.Do<ICommandHandler<DecidePayrollRatesCommand>>(
            "bordro oranı onayı", h => h.Handle(new DecidePayrollRatesCommand(run.Tenant, ratesId, true, run.Audit(DemoUsers.SuperAdmin.Id)), ct));

        var last = run.Timeline.Today.AddMonths(-1);
        var runId = run.NextGuid();
        var payroll = await commands.Ask<ICommandHandler<CreatePayrollRunCommand, Guid>, Guid>(
            "bordro koşusu", h => h.Handle(new CreatePayrollRunCommand(run.Tenant, runId, last.Year, last.Month, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await commands.Do<ICommandHandler<DecidePayrollRunCommand>>(
            "bordro onayı", h => h.Handle(new DecidePayrollRunCommand(run.Tenant, payroll, true, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
        await commands.Do<ICommandHandler<PayPayrollRunCommand>>(
            "bordro ödemesi", h => h.Handle(new PayPayrollRunCommand(run.Tenant, payroll, run.Audit(DemoUsers.Cashier.Id)), ct));
    }
}
