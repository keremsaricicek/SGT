using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.DemoData.Steps;

/// <summary>Puan kuralı (Spec 012 KK3): teorik kazancın her 20 TRY'si 1 puan. Spec 025: dört gözlü; müdür önerir, süper admin onaylar.</summary>
public sealed class LoyaltySeeder(DemoCommands commands) : IDemoStep
{
    public const decimal TryPerPoint = 20m;

    private static readonly Guid ProposalId = Guid.Parse("00000000-0000-0000-0000-00000000d025");

    public int Order => 30;

    public string Name => "Puan kuralı";

    public async Task Run(DemoRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        var defaults = LoyaltyRules.Default;
        await commands.Do<ICommandHandler<ProposeLoyaltyRulesCommand, Guid>>(
            "puan kuralı önerisi",
            async h => (Result)await h.Handle(new ProposeLoyaltyRulesCommand(
                run.Tenant, ProposalId, TryPerPoint, defaults.MinRedeemPoints, defaults.MaxRedeemPoints,
                defaults.Tiers.Silver, defaults.Tiers.Gold, defaults.Tiers.Platinum, defaults.ExpiryMonths, run.Audit(DemoUsers.CasinoManager.Id)), ct));

        // Yeniden çalıştırmada öneri zaten sonuçlanmıştır; bu hata değildir.
        var decided = await commands.Try<ICommandHandler<DecideLoyaltyRulesCommand>>(
            h => h.Handle(new DecideLoyaltyRulesCommand(run.Tenant, ProposalId, true, run.Audit(DemoUsers.SuperAdmin.Id)), ct));
        if (decided.IsFailure && decided.Error != LoyaltyErrors.AlreadyDecided)
        {
            throw new InvalidOperationException($"puan kuralı onayı: {decided.Error.Message}");
        }
    }
}
