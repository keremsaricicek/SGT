using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Application.Payroll;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>
/// İK (S Plus): 8 sahte personel ve geçen ayın bordrosu (öneri, onay, ödeme). Vergi/SGK oranları yalnızca demo yer tutucusudur
/// (gerçek oranlar sahibin kararıdır); dört göz: öneren ve onaylayan farklıdır.
/// </summary>
public sealed class HumanResourcesSeeder(DemoCommands commands) : IDemoStep
{
    private static readonly (string Position, string Department, decimal Gross)[] Posts =
    [
        ("Kasiyer", "Kasa", 42_000m), ("Kasiyer", "Kasa", 42_000m), ("Kurpiyer", "Masalar", 38_000m), ("Kurpiyer", "Masalar", 38_000m),
        ("Pit Boss", "Masalar", 65_000m), ("Slot Teknisyeni", "Slot", 45_000m), ("Barmen", "F&B", 34_000m), ("Resepsiyonist", "Otel", 36_000m),
    ];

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

        var hired = run.Timeline.Today.AddMonths(-8);
        foreach (var (position, department, gross) in Posts)
        {
            var person = run.Names.NextPerson(run.Timeline.Today);
            var details = new EmployeeDetails(person.FirstName, person.LastName, person.BirthDate, person.Nationality, IdentityDocumentType.NationalId, person.DocumentNumber, person.Phone);
            var contract = new ContractData(position, department, ContractKind.Permanent, hired, null, "TRY", gross);
            await commands.Ask<ICommandHandler<HireEmployeeCommand, EmployeeHired>, EmployeeHired>(
                "personel", h => h.Handle(new HireEmployeeCommand(run.Tenant, run.NextGuid(), details, hired, contract, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
        }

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
