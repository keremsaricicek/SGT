using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Application.Scheduling;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>
/// İK kurulumu ve günlük vardiya kayıtları. Personel kurulumda işe alınır (<see cref="Hire"/>, <see cref="DemoRun.Staff"/>);
/// her günün vardiyası <see cref="PlanShift"/> ile o günün saatinde yazılır.
/// </summary>
public sealed class StaffDesk(DemoCommands commands)
{
    private static readonly (string Position, string Department, decimal Gross)[] Posts =
    [
        ("Kasiyer", "Kasa", 42_000m), ("Kasiyer", "Kasa", 42_000m), ("Kurpiyer", "Masalar", 38_000m), ("Kurpiyer", "Masalar", 38_000m),
        ("Pit Boss", "Masalar", 65_000m), ("Slot Teknisyeni", "Slot", 45_000m), ("Barmen", "F&B", 34_000m), ("Resepsiyonist", "Otel", 36_000m),
    ];

    public async Task Hire(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var hired = run.Timeline.Today.AddMonths(-8);
        foreach (var (position, department, gross) in Posts)
        {
            var person = run.Names.NextPerson(run.Timeline.Today);
            var details = new EmployeeDetails(person.FirstName, person.LastName, person.BirthDate, person.Nationality, IdentityDocumentType.NationalId, person.DocumentNumber, person.Phone);
            var contract = new ContractData(position, department, ContractKind.Permanent, hired, null, "TRY", gross);
            var result = await commands.Ask<ICommandHandler<HireEmployeeCommand, EmployeeHired>, EmployeeHired>(
                "personel", h => h.Handle(new HireEmployeeCommand(run.Tenant, run.NextGuid(), details, hired, contract, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
            run.Staff.Add(new DemoStaff(result.EmployeeId, department));
        }
    }

    /// <summary>Bir personelin vardiyası (gün içi saat aralığı, UTC an olarak verilir).</summary>
    public Task PlanShift(DemoRun run, DemoStaff person, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken ct) =>
        commands.Ask<ICommandHandler<PlanShiftCommand, Guid>, Guid>(
            "vardiya",
            h => h.Handle(new PlanShiftCommand(run.Tenant, run.NextGuid(), new EmployeeId(person.Id), startsAt, endsAt, person.Department, run.Audit(DemoUsers.CasinoManager.Id)), ct));
}
