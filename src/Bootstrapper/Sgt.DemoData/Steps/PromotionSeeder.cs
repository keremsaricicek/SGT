using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.DirectComps;
using Sgt.Modules.Loyalty.Application.Promotions;
using Sgt.Modules.Loyalty.Application.Tournaments;

namespace Sgt.DemoData.Steps;

/// <summary>
/// Promosyon kampanyası ve kuponlar (biri bozdurulmuş), turnuva (kayıt, başlangıç, skorlar) ve onay bekleyen doğrudan comp
/// (müdüre bildirim doğurur). Tanımlayan host, karar veren müdür (dört göz). Kimlikler tohumdan gelir.
/// </summary>
public sealed class PromotionSeeder(DemoCommands commands, DemoOutbox outbox) : IDemoStep
{
    public int Order => 84;

    public string Name => "Promosyon kuponu, turnuva ve bekleyen comp";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var host = run.Audit(DemoUsers.Host.Id);
        var manager = DemoUsers.CasinoManager.Id;
        var players = run.Players.Where(p => !p.IsRestricted).Take(4).ToList();
        var until = run.Clock.UtcNow.AddDays(30);

        var promotionId = run.NextGuid();
        await commands.Ask<ICommandHandler<DefinePromotionCommand, Guid>, Guid>(
            "kampanya", h => h.Handle(new DefinePromotionCommand(run.Tenant, promotionId, "HOSGELDIN", "Hoş geldin kuponu (demo)", 250m, "TRY", until, 100, 1, host), ct));
        await commands.Do<ICommandHandler<DecidePromotionCommand>>(
            "kampanya onayı", h => h.Handle(new DecidePromotionCommand(run.Tenant, promotionId, true, run.Audit(manager)), ct));

        var redeemed = await commands.Ask<ICommandHandler<IssueCouponCommand, IssuedCoupon>, IssuedCoupon>(
            "kupon", h => h.Handle(new IssueCouponCommand(run.Tenant, run.NextGuid(), promotionId, players[0].Id, host), ct));
        await commands.Ask<ICommandHandler<IssueCouponCommand, IssuedCoupon>, IssuedCoupon>(
            "kupon 2", h => h.Handle(new IssueCouponCommand(run.Tenant, run.NextGuid(), promotionId, players[1].Id, host), ct));
        await commands.Ask<ICommandHandler<RedeemCouponCommand, RedeemedCoupon>, RedeemedCoupon>(
            "kupon bozdurma", h => h.Handle(new RedeemCouponCommand(run.Tenant, run.NextGuid(), redeemed.Code, run.Audit(DemoUsers.Cashier.Id)), ct));

        // Turnuva: dört oyuncu kayıtlı, başlamış, skorlar girilmiş.
        var tournamentId = run.NextGuid();
        await commands.Ask<ICommandHandler<DefineTournamentCommand, Guid>, Guid>(
            "turnuva", h => h.Handle(new DefineTournamentCommand(run.Tenant, tournamentId, "Cuma Pokeri (demo)", 500m, "TRY", 8, [50m, 30m, 20m], host), ct));
        foreach (var p in players)
        {
            await commands.Ask<ICommandHandler<RegisterTournamentCommand, Guid>, Guid>(
                "turnuva kaydı", h => h.Handle(new RegisterTournamentCommand(run.Tenant, tournamentId, run.NextGuid(), p.Id, host), ct));
        }

        await commands.Do<ICommandHandler<StartTournamentCommand>>("turnuva başlangıcı", h => h.Handle(new StartTournamentCommand(run.Tenant, tournamentId, host), ct));
        var score = 1_000m;
        foreach (var p in players)
        {
            var value = score;
            await commands.Do<ICommandHandler<SetScoreCommand>>("turnuva skoru", h => h.Handle(new SetScoreCommand(run.Tenant, tournamentId, p.Id, value, host), ct));
            score += 750m;
        }

        // Eşik üstü comp onay bekler: müdüre bildirim düşer.
        await commands.Ask<ICommandHandler<GiveDirectCompCommand, Guid>, Guid>(
            "bekleyen comp", h => h.Handle(new GiveDirectCompCommand(run.Tenant, run.NextGuid(), players[2].Id, "Food", "TRY", 2_500m, "Akşam yemeği ikramı (demo)", host), ct));
        await outbox.DrainAll(ct);
    }
}
