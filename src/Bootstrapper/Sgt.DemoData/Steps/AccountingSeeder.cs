using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Chart;
using Sgt.Modules.Accounting.Application.Mapping;

namespace Sgt.DemoData.Steps;

/// <summary>
/// Muhasebe (S Plus): standart hesap planı ve olay eşlemeleri (öneri: casino müdürü, onay: süper admin; dört göz).
/// Eşlemeler otel/F&amp;B olaylarından önce etkin olmalıdır; sonraki olaylar yevmiyeye düşer.
/// </summary>
public sealed class AccountingMappingSeeder(DemoCommands commands) : IDemoStep
{
    private static readonly (string Key, string Debit, string Credit)[] Mappings =
    [
        ("fb.cash_received", "100", "600"),
        ("fb.room_charge", "120", "600"),
        ("fb.comp_redeemed", "631", "600"),
        ("hotel.charge.room", "120", "600"),
        ("hotel.charge.spa", "120", "600"),
        ("hotel.payment.cash", "100", "120"),
        ("hotel.payment.comp", "631", "120"),
    ];

    public int Order => 55;

    public string Name => "Muhasebe hesap planı ve eşlemeler";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        await commands.Ask<ICommandHandler<SeedStandardChartCommand, SeedResult>, SeedResult>(
            "hesap planı", h => h.Handle(new SeedStandardChartCommand(run.Tenant, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
        foreach (var (key, debit, credit) in Mappings)
        {
            var id = await commands.Ask<ICommandHandler<ProposeMappingCommand, Guid>, Guid>(
                "eşleme önerisi", h => h.Handle(new ProposeMappingCommand(run.Tenant, run.NextGuid(), key, debit, credit, null, null, run.Audit(DemoUsers.CasinoManager.Id)), ct));
            await commands.Do<ICommandHandler<DecideMappingCommand>>(
                "eşleme onayı", h => h.Handle(new DecideMappingCommand(run.Tenant, id, true, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
        }
    }
}
