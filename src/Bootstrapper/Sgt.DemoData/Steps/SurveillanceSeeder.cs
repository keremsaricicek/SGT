using Sgt.BuildingBlocks;
using Sgt.Modules.Audit.Application.Incidents;
using Sgt.Modules.Audit.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>Gözetim olayı (Spec 080): pit boss açar, müdür not düşer; kapanış istenmez, olay açık kalır. Metinlerde kişisel veri yoktur.</summary>
public sealed class SurveillanceSeeder(DemoCommands commands, DemoOutbox outbox) : IDemoStep
{
    public int Order => 87;

    public string Name => "Gözetim olayı";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var incidentId = run.NextGuid();
        var table = run.Tables[0];
        await commands.Ask<ICommandHandler<OpenIncidentCommand, Guid>, Guid>(
            "gözetim olayı",
            h => h.Handle(new OpenIncidentCommand(
                run.Tenant, incidentId, "Masa farkı incelemesi (demo)", IncidentCategory.Procedure, IncidentSeverity.Medium, $"Masa {table.Code}", "CAM-12",
                PlayerNumber(run), "Drop sayımında fark işaretlendi; kayıt incelenecek.",
                run.Clock.UtcNow.AddMinutes(-45), run.Audit(DemoUsers.PitBoss.Id)), ct));
        await commands.Do<ICommandHandler<AddIncidentNoteCommand>>(
            "olay notu", h => h.Handle(new AddIncidentNoteCommand(run.Tenant, incidentId, run.NextGuid(), "Kamera kaydı kontrol edildi, tutanak hazırlanıyor.", run.Audit(DemoUsers.CasinoManager.Id)), ct));
        await outbox.DrainAll(ct);
    }

    // Oyuncu numarası kayıt sırasından türer (P000001...).
    private static string PlayerNumber(DemoRun run) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"P{run.Players.FindIndex(p => !p.IsRestricted) + 1:D6}");
}
