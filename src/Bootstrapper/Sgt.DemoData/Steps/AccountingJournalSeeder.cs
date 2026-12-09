using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Journals;

namespace Sgt.DemoData.Steps;

/// <summary>Elle muhasebe kayıtları (sermaye, kira, tedarikçi faturası). Otomatik kayıtlar olaylardan gelir.</summary>
public sealed class AccountingJournalSeeder(DemoCommands commands) : IDemoStep
{
    public int Order => 95;

    public string Name => "Muhasebe kayıtları";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var day = run.Timeline.Today.AddDays(-3);
        await Post(run, day.AddDays(-2), "Kasaya sermaye aktarımı (demo)", [("100", "Debit", 500_000m), ("500", "Credit", 500_000m)], ct);
        await Post(run, day.AddDays(-1), "Aylık kira ödemesi (demo)", [("632", "Debit", 85_000m), ("102", "Credit", 85_000m)], ct);
        await Post(run, day, "İçecek tedarikçisi faturası (demo)", [("153", "Debit", 24_000m), ("320", "Credit", 24_000m)], ct);
    }

    private async Task Post(DemoRun run, DateOnly day, string description, (string Account, string Side, decimal Amount)[] lines, CancellationToken ct)
    {
        var manual = lines.Select(l => new ManualLine(l.Account, "TRY", l.Side, l.Amount, null)).ToList();
        await commands.Ask<ICommandHandler<PostJournalCommand, Guid>, Guid>(
            "muhasebe kaydı", h => h.Handle(new PostJournalCommand(run.Tenant, run.NextGuid(), day, description, manual, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
    }
}
