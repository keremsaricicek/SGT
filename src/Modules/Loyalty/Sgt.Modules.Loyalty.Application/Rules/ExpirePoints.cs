using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Rules;

public sealed record ExpirePointsCommand(TenantId TenantId, DateOnly Day, int BatchSize, AuditContext Audit);

public sealed record ExpiryResult(int AccountsChecked, int AccountsExpired, long PointsExpired);

/// <summary>
/// Son kullanma toplu işi (Spec 025 KK7): deterministik anahtar (tenant + gün), parti parti commit,
/// aynı gün ikinci çalıştırma etkisiz.
/// </summary>
public sealed class ExpirePointsHandler(
    ILoyaltyRuleStore rules, IExpiryCandidates candidates, ILoyaltyAccountRepository accounts, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ExpirePointsCommand, ExpiryResult>
{
    public const int DefaultBatchSize = 200;
    private const int MaxBatchSize = 1_000;

    public async Task<Result<ExpiryResult>> Handle(ExpirePointsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Day > clock.LocalToday())
        {
            return LoyaltyErrors.ExpiryDateInFuture;
        }

        var current = await rules.Current(command.TenantId, ct);
        if (current.ExpiryMonths == 0)
        {
            return new ExpiryResult(0, 0, 0);
        }

        var batch = command.BatchSize is > 0 and <= MaxBatchSize ? command.BatchSize : DefaultBatchSize;
        var cutoff = BusinessDay.For(command.Day).Start.AddMonths(-current.ExpiryMonths);
        var runId = ExpiryRun.IdFor(command.TenantId, command.Day);
        var basis = $"son kullanma {current.ExpiryMonths} ay, kesit {cutoff:yyyy-MM-dd}, kural v{current.Version}";
        int checkedCount = 0, expiredCount = 0;
        long points = 0;
        Guid? after = null;

        while (true)
        {
            var due = await candidates.PlayersDue(command.TenantId, cutoff, runId, after, batch, ct);
            if (due.Count == 0)
            {
                break;
            }

            foreach (var playerId in due)
            {
                var account = await accounts.Get(command.TenantId, playerId, ct);
                var expired = account?.ExpireBefore(runId, cutoff, command.Audit, clock.UtcNow, basis) ?? 0;
                checkedCount++;
                if (expired > 0)
                {
                    expiredCount++;
                    points += expired;
                }
            }

            await unitOfWork.Commit(ct);
            unitOfWork.Release();
            after = due[^1];
            if (due.Count < batch)
            {
                break;
            }
        }

        return new ExpiryResult(checkedCount, expiredCount, points);
    }
}
