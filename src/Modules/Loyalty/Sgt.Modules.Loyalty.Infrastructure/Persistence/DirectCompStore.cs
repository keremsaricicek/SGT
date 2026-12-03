using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

internal sealed class DirectCompRepository(LoyaltyDbContext db, TrackedLoyalty tracked) : IDirectCompRepository, IDirectCompReader
{
    public async Task<DirectComp?> Get(TenantId tenantId, Guid compId, CancellationToken ct)
    {
        var existing = tracked.DirectComps.Keys.SingleOrDefault(c => c.TenantId == tenantId && c.Id == compId);
        if (existing is not null)
        {
            return existing;
        }

        var row = await db.DirectComps.SingleOrDefaultAsync(c => c.TenantId == tenantId.Value && c.Id == compId, ct);
        if (row is null)
        {
            return null;
        }

        var comp = ToDomain(row);
        tracked.DirectComps[comp] = row;
        return comp;
    }

    public void Add(DirectComp comp) => tracked.DirectComps[comp] = null;

    public async Task<decimal> CommittedTotalTry(TenantId tenantId, UserId giver, BusinessDay day, Guid? excludeCompId, CancellationToken ct)
    {
        var rejected = nameof(DirectCompStatus.Rejected);
        return await db.DirectComps.AsNoTracking()
            .Where(c => c.TenantId == tenantId.Value && c.RequestedBy == giver.Value && c.RequestedAt >= day.Start && c.RequestedAt < day.End
                && c.Status != rejected && (excludeCompId == null || c.Id != excludeCompId))
            .SumAsync(c => c.TryAmount, ct);
    }

    /// <summary>
    /// Açık işlem başlatır ve (tenant, veren, gün) için pg_advisory_xact_lock alır: limit okuma ile yazma aynı kilit altında olur.
    /// İşlem UnitOfWork.Commit'te tamamlanır; erken dönüşte kapsam sonunda geri alınır.
    /// </summary>
    public async Task LockGiverDay(TenantId tenantId, UserId giver, BusinessDay day, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"loyalty.comp:{tenantId.Value:N}:{giver.Value:N}:{day.Date:yyyyMMdd}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public async Task<IReadOnlyList<DirectComp>> List(TenantId tenantId, DirectCompPageRequest page, CancellationToken ct)
    {
        var query = db.DirectComps.AsNoTracking().Where(c => c.TenantId == tenantId.Value);
        if (page.PlayerId is { } player)
        {
            query = query.Where(c => c.PlayerId == player);
        }

        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(c => c.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(c => c.RequestedAt < at || (c.RequestedAt == at && c.Id.CompareTo(id) < 0));
        }

        var rows = await query.OrderByDescending(c => c.RequestedAt).ThenByDescending(c => c.Id).Take(page.Take + 1).ToListAsync(ct);
        return rows.Select(ToDomain).ToList();
    }

    private static DirectComp ToDomain(DirectCompRow row) => DirectComp.Restore(
        row.Id, new TenantId(row.TenantId), row.PlayerId, Enum.Parse<CompKind>(row.Kind), Money.Of(row.Amount, row.Currency), row.TryRate, row.TryAmount,
        row.Description, row.RequestedAt, new UserId(row.RequestedBy), Enum.Parse<DirectCompStatus>(row.Status),
        row.DecidedBy is null && Enum.Parse<DirectCompStatus>(row.Status) == DirectCompStatus.Granted
            ? null
            : FourEyesDecision.Restore(
                new UserId(row.RequestedBy),
                Enum.Parse<DirectCompStatus>(row.Status) switch
                {
                    DirectCompStatus.Approved => DecisionStatus.Approved,
                    DirectCompStatus.Rejected => DecisionStatus.Rejected,
                    _ => DecisionStatus.Pending,
                },
                row.DecidedBy is { } by ? new UserId(by) : null,
                row.DecidedAt));
}

internal sealed class CompPolicyStore(LoyaltyDbContext db, TrackedLoyalty tracked) : ICompPolicyStore
{
    public async Task<CompPolicy> Current(TenantId tenantId, CancellationToken ct)
    {
        var row = await db.CompPolicies.AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == tenantId.Value, ct);
        return row is null ? CompPolicy.Default : CompPolicy.Restore(row.MaxPerComp, row.ApprovalThreshold, row.DailyUserLimit);
    }

    public async Task<CompPolicyProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        var existing = tracked.Proposals.Keys.SingleOrDefault(p => p.TenantId == tenantId && p.Id == proposalId);
        if (existing is not null)
        {
            return existing;
        }

        var row = await db.CompPolicyProposals.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        var proposal = CompPolicyProposal.Restore(
            row.Id, tenantId, CompPolicy.Restore(row.MaxPerComp, row.ApprovalThreshold, row.DailyUserLimit), row.RequestedAt,
            FourEyesDecision.Restore(new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } by ? new UserId(by) : null, row.DecidedAt));
        tracked.Proposals[proposal] = row;
        return proposal;
    }

    public void Add(CompPolicyProposal proposal) => tracked.Proposals[proposal] = null;

    public void Apply(TenantId tenantId, CompPolicy policy)
    {
        var row = db.CompPolicies.Find(tenantId.Value);
        if (row is null)
        {
            db.CompPolicies.Add(new CompPolicyRow
            {
                TenantId = tenantId.Value, MaxPerComp = policy.MaxPerComp, ApprovalThreshold = policy.ApprovalThreshold, DailyUserLimit = policy.DailyUserLimit,
            });
            return;
        }

        row.MaxPerComp = policy.MaxPerComp;
        row.ApprovalThreshold = policy.ApprovalThreshold;
        row.DailyUserLimit = policy.DailyUserLimit;
    }
}
