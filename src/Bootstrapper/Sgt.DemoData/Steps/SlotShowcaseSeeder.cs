using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Handpays;
using Sgt.Modules.Slot.Application.Progressive;
using Sgt.Modules.Slot.Application.Sessions;
using Sgt.Modules.Slot.Application.Tito;
using Sgt.Modules.Slot.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>
/// S Slot vitrini: el ödemesi (jackpot) kaydı + onayı, oyuncu kartlı oturum, TITO bileti ve progressive jackpot (tanım, katkı, vuruş).
/// Slot müdürü kaydeder, casino müdürü onaylar (dört göz). Kimlikler tohumdan gelir.
/// </summary>
public sealed class SlotShowcaseSeeder(DemoCommands commands, DemoOutbox outbox) : IDemoStep
{
    public int Order => 83;

    public string Name => "S Slot el ödemesi, oturum, TITO, progressive";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var slotMgr = run.Audit(DemoUsers.SlotManager.Id);
        var now = run.Clock.UtcNow;
        var machines = run.Slots;
        var player = run.Players.First(p => !p.IsRestricted);

        // El ödemesi: biri onaylı (Finance'te bekleyen kasa ödemesi doğar), biri onay bekler.
        var approvedId = run.NextGuid();
        var jackpot = machines[1];
        await commands.Ask<ICommandHandler<RecordHandpayCommand, Guid>, Guid>(
            "el ödemesi",
            h => h.Handle(new RecordHandpayCommand(run.Tenant, approvedId, jackpot.AssetNumber, HandpayKind.Jackpot, 12_500m, jackpot.Currency, 0m, player.Id, now.AddMinutes(-30), "Makine jackpot (demo)", slotMgr), ct));
        await commands.Do<ICommandHandler<DecideHandpayCommand>>(
            "el ödemesi onayı", h => h.Handle(new DecideHandpayCommand(run.Tenant, approvedId, true, run.Audit(DemoUsers.CasinoManager.Id)), ct));
        var waiting = machines[2];
        await commands.Ask<ICommandHandler<RecordHandpayCommand, Guid>, Guid>(
            "bekleyen el ödemesi",
            h => h.Handle(new RecordHandpayCommand(run.Tenant, run.NextGuid(), waiting.AssetNumber, HandpayKind.CancelCredit, 1_850m, waiting.Currency, 0m, null, now.AddMinutes(-10), "Kredi iptali (demo)", slotMgr), ct));

        // Oyuncu kartlı oturum: bir makinede açık kalır.
        var seat = machines[3];
        await commands.Ask<ICommandHandler<CardInCommand, Guid>, Guid>(
            "kart takma", h => h.Handle(new CardInCommand(run.Tenant, run.NextGuid(), seat.AssetNumber, player.Id, slotMgr), ct));

        // TITO: biri bozdurulmayı bekleyen basılmış bilet, biri kasada bozdurulmuş.
        var ticketMachine = machines[4];
        await commands.Ask<ICommandHandler<IssueTitoCommand, Guid>, Guid>(
            "TITO bileti",
            h => h.Handle(new IssueTitoCommand(run.Tenant, run.NextGuid(), "700000000000000001", ticketMachine.AssetNumber, 1_200m, ticketMachine.Currency, now.AddHours(-2), 30, slotMgr), ct));
        await commands.Ask<ICommandHandler<IssueTitoCommand, Guid>, Guid>(
            "TITO bileti 2",
            h => h.Handle(new IssueTitoCommand(run.Tenant, run.NextGuid(), "700000000000000002", ticketMachine.AssetNumber, 600m, ticketMachine.Currency, now.AddHours(-1), 30, slotMgr), ct));
        await commands.Ask<ICommandHandler<RedeemTitoCommand, TitoRedemption>, TitoRedemption>(
            "TITO bozdurma", h => h.Handle(new RedeemTitoCommand(run.Tenant, "700000000000000002", run.Audit(DemoUsers.Cashier.Id)), ct));

        // Progressive: tanım (onay yok), katkılar, vuruş isteği + müdür onayı.
        var jackpotId = run.NextGuid();
        await commands.Ask<ICommandHandler<DefineProgressiveCommand, Guid>, Guid>(
            "progressive tanımı",
            h => h.Handle(new DefineProgressiveCommand(run.Tenant, jackpotId, "PROG-MAJOR", "Büyük Ödül", ProgressiveLevel.Major, "TRY", 50_000m, 2m, 500_000m, slotMgr), ct));
        for (var i = 0; i < 8; i++)
        {
            await commands.Ask<ICommandHandler<ContributeProgressiveCommand, ContributionResult>, ContributionResult>(
                "progressive katkısı", h => h.Handle(new ContributeProgressiveCommand(run.Tenant, jackpotId, run.NextGuid(), 10_000m, slotMgr), ct));
        }

        var hitId = run.NextGuid();
        await commands.Ask<ICommandHandler<RequestProgressiveHitCommand, Guid>, Guid>(
            "progressive vuruşu", h => h.Handle(new RequestProgressiveHitCommand(run.Tenant, hitId, jackpotId, machines[5].AssetNumber, "Vuruş (demo)", slotMgr), ct));
        var award = (await commands.Query<ListProgressiveHitsQuery, IReadOnlyList<ProgressiveHitView>>(new ListProgressiveHitsQuery(run.Tenant, true), ct)).Single(x => x.HitId == hitId).ExpectedAward;
        await commands.Do<ICommandHandler<DecideProgressiveHitCommand>>(
            "progressive vuruş onayı", h => h.Handle(new DecideProgressiveHitCommand(run.Tenant, hitId, true, award, run.Audit(DemoUsers.CasinoManager.Id)), ct));

        // İkinci progressive ödülü büyür, vuruş beklemez (liste ekranında bakiye görünür).
        await commands.Ask<ICommandHandler<DefineProgressiveCommand, Guid>, Guid>(
            "progressive tanımı 2",
            h => h.Handle(new DefineProgressiveCommand(run.Tenant, run.NextGuid(), "PROG-MINI", "Mini Ödül", ProgressiveLevel.Mini, "TRY", 5_000m, 0.5m, null, slotMgr), ct));
        await outbox.DrainAll(ct);
    }
}
