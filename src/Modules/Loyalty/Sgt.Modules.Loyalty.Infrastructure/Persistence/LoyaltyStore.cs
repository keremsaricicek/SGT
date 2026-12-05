using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

internal sealed class TrackedLoyalty
{
    public Dictionary<LoyaltyAccount, AccountRow?> Accounts { get; } = [];

    public Dictionary<CompRequest, CompRequestRow?> Comps { get; } = [];

    public Dictionary<PointsAdjustmentRequest, AdjustmentRequestRow?> Adjustments { get; } = [];

    public Dictionary<DirectComp, DirectCompRow?> DirectComps { get; } = [];

    public Dictionary<CompPolicyProposal, CompPolicyProposalRow?> Proposals { get; } = [];

    public Dictionary<LoyaltyRulesProposal, RuleProposalRow?> RuleProposals { get; } = [];

    public Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? Transaction { get; set; }

    public List<IIntegrationEvent> ExtraEvents { get; } = [];
}

internal sealed class LoyaltyAccountRepository(LoyaltyDbContext db, TrackedLoyalty tracked) : ILoyaltyAccountRepository
{
    public async Task<LoyaltyAccount?> Get(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var existing = tracked.Accounts.Keys.SingleOrDefault(a => a.TenantId == tenantId && a.PlayerId == playerId);
        if (existing is not null)
        {
            return existing;
        }

        var row = await db.Accounts.Include(a => a.Entries).SingleOrDefaultAsync(a => a.TenantId == tenantId.Value && a.PlayerId == playerId, ct);
        if (row is null)
        {
            return null;
        }

        var account = LoyaltyAccount.Restore(tenantId, playerId, row.Entries.OrderBy(e => e.At).Select(e => new PointsEntry(
            e.Id, Enum.Parse<PointsEntryKind>(e.Kind), e.Points, e.SourceId,
            new AuditContext(new UserId(e.ActorId), e.Terminal, ReasonCode.Of(e.ReasonCode), e.CorrelationId), e.At, e.RuleVersion)));
        tracked.Accounts[account] = row;
        return account;
    }

    public void Add(LoyaltyAccount account) => tracked.Accounts[account] = null;
}

internal sealed class ApprovalRequestRepository(LoyaltyDbContext db, TrackedLoyalty tracked) : IApprovalRequestRepository
{
    public async Task<CompRequest?> GetComp(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        var row = await db.Comps.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == requestId, ct);
        if (row is null)
        {
            return null;
        }

        var request = CompRequest.Restore(row.Id, tenantId, row.PlayerId, row.Points, row.Text, row.RequestedAt, ToDecision(row));
        tracked.Comps[request] = row;
        return request;
    }

    public async Task<PointsAdjustmentRequest?> GetAdjustment(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        var row = await db.Adjustments.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == requestId, ct);
        if (row is null)
        {
            return null;
        }

        var request = PointsAdjustmentRequest.Restore(row.Id, tenantId, row.PlayerId, row.Points, row.Text, row.RequestedAt, ToDecision(row));
        tracked.Adjustments[request] = row;
        return request;
    }

    public void Add(CompRequest request) => tracked.Comps[request] = null;

    public void Add(PointsAdjustmentRequest request) => tracked.Adjustments[request] = null;

    private static FourEyesDecision ToDecision(RequestRow row) => FourEyesDecision.Restore(
        new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } by ? new UserId(by) : null, row.DecidedAt);
}

internal sealed class AdjustmentReader(LoyaltyDbContext db) : IAdjustmentReader
{
    public async Task<IReadOnlyList<AdjustmentRow>> List(TenantId tenantId, AdjustmentPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Adjustments.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take + 1)
            .Select(r => new AdjustmentRow(r.Id, r.PlayerId, r.Points, r.Text, r.Status, r.RequestedAt, r.RequestedBy, r.DecidedBy, r.DecidedAt))
            .ToListAsync(ct);
    }
}

internal sealed class ProposalReader(LoyaltyDbContext db) : IProposalReader
{
    public async Task<IReadOnlyList<RuleProposalView>> ListRules(TenantId tenantId, ProposalPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.RuleProposals.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take + 1)
            .Select(r => new RuleProposalView(r.Id, r.BaseVersion, r.TryPerPoint, r.MinRedeemPoints, r.MaxRedeemPoints, r.SilverFrom, r.GoldFrom, r.PlatinumFrom, r.ExpiryMonths,
                r.Status, r.RequestedAt, r.RequestedBy, r.DecidedBy, r.DecidedAt))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CompPolicyProposalView>> ListCompPolicies(TenantId tenantId, ProposalPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.CompPolicyProposals.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take + 1)
            .Select(r => new CompPolicyProposalView(r.Id, r.MaxPerComp, r.ApprovalThreshold, r.DailyUserLimit, r.Status, r.RequestedAt, r.RequestedBy, r.DecidedBy, r.DecidedAt))
            .ToListAsync(ct);
    }
}

internal sealed class LoyaltyRuleStore(LoyaltyDbContext db, TrackedLoyalty tracked) : ILoyaltyRuleStore
{
    public async Task<LoyaltyRules> Current(TenantId tenantId, CancellationToken ct)
    {
        var row = await db.RuleSets.AsNoTracking().Where(r => r.TenantId == tenantId.Value).OrderByDescending(r => r.Version).FirstOrDefaultAsync(ct);
        return row is null
            ? LoyaltyRules.Default
            : LoyaltyRules.Restore(row.Version, row.TryPerPoint, row.MinRedeemPoints, row.MaxRedeemPoints, new TierThresholds(row.SilverFrom, row.GoldFrom, row.PlatinumFrom), row.ExpiryMonths);
    }

    public async Task<LoyaltyRules?> Get(TenantId tenantId, int version, CancellationToken ct)
    {
        if (version == 0)
        {
            return LoyaltyRules.Default;
        }

        var row = await db.RuleSets.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Version == version, ct);
        return row is null
            ? null
            : LoyaltyRules.Restore(row.Version, row.TryPerPoint, row.MinRedeemPoints, row.MaxRedeemPoints, new TierThresholds(row.SilverFrom, row.GoldFrom, row.PlatinumFrom), row.ExpiryMonths);
    }

    public async Task<LoyaltyRulesProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        var existing = tracked.RuleProposals.Keys.SingleOrDefault(p => p.TenantId == tenantId && p.Id == proposalId);
        if (existing is not null)
        {
            return existing;
        }

        var row = await db.RuleProposals.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        var proposal = LoyaltyRulesProposal.Restore(
            row.Id, tenantId,
            LoyaltyRules.Restore(0, row.TryPerPoint, row.MinRedeemPoints, row.MaxRedeemPoints, new TierThresholds(row.SilverFrom, row.GoldFrom, row.PlatinumFrom), row.ExpiryMonths),
            row.BaseVersion, row.RequestedAt,
            FourEyesDecision.Restore(new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } by ? new UserId(by) : null, row.DecidedAt));
        tracked.RuleProposals[proposal] = row;
        return proposal;
    }

    public void Add(LoyaltyRulesProposal proposal) => tracked.RuleProposals[proposal] = null;

    public void Publish(TenantId tenantId, LoyaltyRules rules, int version, Guid proposalId, UserId approvedBy, DateTimeOffset at) =>
        db.RuleSets.Add(new RuleSetRow
        {
            TenantId = tenantId.Value, Version = version, TryPerPoint = rules.TryPerPoint, MinRedeemPoints = rules.MinRedeemPoints, MaxRedeemPoints = rules.MaxRedeemPoints,
            SilverFrom = rules.Tiers.Silver, GoldFrom = rules.Tiers.Gold, PlatinumFrom = rules.Tiers.Platinum, ExpiryMonths = rules.ExpiryMonths,
            EffectiveAt = at, ProposalId = proposalId, ApprovedBy = approvedBy.Value,
        });
}

internal sealed class ExpiryCandidates(LoyaltyDbContext db) : IExpiryCandidates
{
    public async Task<IReadOnlyList<Guid>> PlayersDue(TenantId tenantId, DateTimeOffset cutoff, Guid runId, Guid? afterPlayerId, int take, CancellationToken ct)
    {
        var earned = nameof(PointsEntryKind.Earned);
        var expired = nameof(PointsEntryKind.Expired);
        var entries = db.Set<PointsEntryRow>().AsNoTracking();
        var query = db.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value
            && entries.Any(e => e.TenantId == a.TenantId && e.PlayerId == a.PlayerId && e.Kind == earned && e.At < cutoff)
            && !entries.Any(e => e.TenantId == a.TenantId && e.PlayerId == a.PlayerId && e.Kind == expired && e.SourceId == runId));
        if (afterPlayerId is { } after)
        {
            query = query.Where(a => a.PlayerId.CompareTo(after) > 0);
        }

        return await query.OrderBy(a => a.PlayerId).Select(a => a.PlayerId).Take(take).ToListAsync(ct);
    }
}

internal sealed class LoyaltyInbox(LoyaltyDbContext db, IClock clock) : EfInbox<LoyaltyDbContext>(db, clock), ILoyaltyInbox;

internal sealed class LoyaltyUnitOfWork(LoyaltyDbContext db, TrackedLoyalty tracked, IntegrationEventSerializer serializer) : ILoyaltyUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        foreach (var (account, existing) in tracked.Accounts.ToList())
        {
            var row = existing ?? db.Accounts.Add(new AccountRow { TenantId = account.TenantId.Value, PlayerId = account.PlayerId }).Entity;
            tracked.Accounts[account] = row;
            var persisted = row.Entries.Select(e => e.Id).ToHashSet();
            row.Entries.AddRange(account.Entries.Where(e => !persisted.Contains(e.Id)).Select(e => new PointsEntryRow
            {
                Id = e.Id, TenantId = account.TenantId.Value, PlayerId = account.PlayerId, Kind = e.Kind.ToString(), Points = e.Points, SourceId = e.SourceId,
                ActorId = e.Audit.Actor.Value, Terminal = e.Audit.Terminal, ReasonCode = e.Audit.Reason.Value, CorrelationId = e.Audit.CorrelationId, At = e.At,
                RuleVersion = e.RuleVersion,
            }));
            row.EntryCount = account.Entries.Count;
            Publish(account.TenantId, account.PendingChanges);
            account.ClearPendingChanges();
        }

        foreach (var (request, existing) in tracked.Comps.ToList())
        {
            var row = existing ?? db.Comps.Add(new CompRequestRow()).Entity;
            tracked.Comps[request] = row;
            Copy(row, request.Id, request.TenantId, request.PlayerId, request.Points, request.Description, request.RequestedAt, request.Decision);
            Publish(request.TenantId, request.PendingChanges);
            request.ClearPendingChanges();
        }

        foreach (var (request, existing) in tracked.Adjustments.ToList())
        {
            var row = existing ?? db.Adjustments.Add(new AdjustmentRequestRow()).Entity;
            tracked.Adjustments[request] = row;
            Copy(row, request.Id, request.TenantId, request.PlayerId, request.Points, request.Note, request.RequestedAt, request.Decision);
            Publish(request.TenantId, request.PendingChanges);
            request.ClearPendingChanges();
        }

        foreach (var (comp, existing) in tracked.DirectComps.ToList())
        {
            var row = existing ?? db.DirectComps.Add(new DirectCompRow()).Entity;
            tracked.DirectComps[comp] = row;
            CopyComp(row, comp);
            PublishComp(comp);
            comp.ClearPendingChanges();
        }

        foreach (var (proposal, existing) in tracked.Proposals.ToList())
        {
            var row = existing ?? db.CompPolicyProposals.Add(new CompPolicyProposalRow()).Entity;
            tracked.Proposals[proposal] = row;
            CopyProposal(row, proposal);
            Publish(proposal.TenantId, proposal.PendingChanges);
            proposal.ClearPendingChanges();
        }

        foreach (var (proposal, existing) in tracked.RuleProposals.ToList())
        {
            var row = existing ?? db.RuleProposals.Add(new RuleProposalRow()).Entity;
            tracked.RuleProposals[proposal] = row;
            CopyRuleProposal(row, proposal);
            Publish(proposal.TenantId, proposal.PendingChanges);
            proposal.ClearPendingChanges();
        }

        foreach (var e in tracked.ExtraEvents)
        {
            db.Set<OutboxMessage>().Add(serializer.ToOutbox(e));
        }

        tracked.ExtraEvents.Clear();

        try
        {
            await db.SaveChangesAsync(ct);
            if (tracked.Transaction is { } transaction)
            {
                await transaction.CommitAsync(ct);
                await transaction.DisposeAsync();
                tracked.Transaction = null;
            }
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Puan hesabı veya istek aynı anda değişti; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı hesap veya istek aynı anda oluşturuldu; tekrar deneyin.", e);
        }
    }

    private static void Copy(RequestRow row, Guid id, TenantId tenantId, Guid playerId, long points, string text, DateTimeOffset at, FourEyesDecision decision)
    {
        row.Id = id;
        row.TenantId = tenantId.Value;
        row.PlayerId = playerId;
        row.Points = points;
        row.Text = text;
        row.RequestedAt = at;
        row.RequestedBy = decision.RequestedBy.Value;
        row.Status = decision.Status.ToString();
        row.DecidedBy = decision.DecidedBy?.Value;
        row.DecidedAt = decision.DecidedAt;
    }

    public void Release()
    {
        tracked.Accounts.Clear();
        tracked.Comps.Clear();
        tracked.Adjustments.Clear();
        tracked.DirectComps.Clear();
        tracked.Proposals.Clear();
        tracked.RuleProposals.Clear();
        db.ChangeTracker.Clear();
    }

    private static void CopyRuleProposal(RuleProposalRow row, LoyaltyRulesProposal proposal)
    {
        row.Id = proposal.Id;
        row.TenantId = proposal.TenantId.Value;
        row.BaseVersion = proposal.BaseVersion;
        row.TryPerPoint = proposal.Proposed.TryPerPoint;
        row.MinRedeemPoints = proposal.Proposed.MinRedeemPoints;
        row.MaxRedeemPoints = proposal.Proposed.MaxRedeemPoints;
        row.SilverFrom = proposal.Proposed.Tiers.Silver;
        row.GoldFrom = proposal.Proposed.Tiers.Gold;
        row.PlatinumFrom = proposal.Proposed.Tiers.Platinum;
        row.ExpiryMonths = proposal.Proposed.ExpiryMonths;
        row.RequestedAt = proposal.RequestedAt;
        row.RequestedBy = proposal.Decision.RequestedBy.Value;
        row.Status = proposal.Decision.Status.ToString();
        row.DecidedBy = proposal.Decision.DecidedBy?.Value;
        row.DecidedAt = proposal.Decision.DecidedAt;
        foreach (var c in proposal.PendingChanges)
        {
            if (c.Kind == LoyaltyChangeKind.RuleSetProposed)
            {
                (row.Terminal, row.ReasonCode, row.CorrelationId) = (c.Audit.Terminal, c.Audit.Reason.Value, c.Audit.CorrelationId);
            }
            else
            {
                (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (c.Audit.Terminal, c.Audit.Reason.Value, c.Audit.CorrelationId);
            }
        }
    }

    private static void CopyComp(DirectCompRow row, DirectComp comp)
    {
        row.Id = comp.Id;
        row.TenantId = comp.TenantId.Value;
        row.PlayerId = comp.PlayerId;
        row.Kind = comp.Kind.ToString();
        row.Currency = comp.Amount.Currency;
        row.Amount = comp.Amount.Amount;
        row.TryRate = comp.TryRate;
        row.TryAmount = comp.TryAmount;
        row.Description = comp.Description;
        row.RequestedAt = comp.RequestedAt;
        row.RequestedBy = comp.RequestedBy.Value;
        row.Status = comp.Status.ToString();
        row.DecidedBy = comp.Decision?.DecidedBy?.Value;
        row.DecidedAt = comp.Decision?.DecidedAt;
        foreach (var c in comp.PendingChanges)
        {
            if (c.Kind is DirectCompChangeKind.Granted or DirectCompChangeKind.PendingApproval)
            {
                (row.Terminal, row.ReasonCode, row.CorrelationId) = (c.Audit.Terminal, c.Audit.Reason.Value, c.Audit.CorrelationId);
            }
            else
            {
                (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (c.Audit.Terminal, c.Audit.Reason.Value, c.Audit.CorrelationId);
            }
        }
    }

    private static void CopyProposal(CompPolicyProposalRow row, CompPolicyProposal proposal)
    {
        row.Id = proposal.Id;
        row.TenantId = proposal.TenantId.Value;
        row.MaxPerComp = proposal.Proposed.MaxPerComp;
        row.ApprovalThreshold = proposal.Proposed.ApprovalThreshold;
        row.DailyUserLimit = proposal.Proposed.DailyUserLimit;
        row.RequestedAt = proposal.RequestedAt;
        row.RequestedBy = proposal.Decision.RequestedBy.Value;
        row.Status = proposal.Decision.Status.ToString();
        row.DecidedBy = proposal.Decision.DecidedBy?.Value;
        row.DecidedAt = proposal.Decision.DecidedAt;
        foreach (var c in proposal.PendingChanges)
        {
            if (c.Kind == LoyaltyChangeKind.CompPolicyProposed)
            {
                (row.Terminal, row.ReasonCode, row.CorrelationId) = (c.Audit.Terminal, c.Audit.Reason.Value, c.Audit.CorrelationId);
            }
            else
            {
                (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (c.Audit.Terminal, c.Audit.Reason.Value, c.Audit.CorrelationId);
            }
        }
    }

    /// <summary>Olay doğrudan kayıttan kurulur: adım + o anki kur/TRY karşılığı. Nakit comp etkinleşince Finance olayı da üretilir.</summary>
    private void PublishComp(DirectComp comp)
    {
        foreach (var c in comp.PendingChanges)
        {
            db.Set<OutboxMessage>().Add(serializer.ToOutbox(new DirectCompChangedV1(
                c.Id, c.Audit.CorrelationId, c.At, comp.TenantId, c.Audit, comp.Id, comp.PlayerId, c.Kind.ToString(), comp.Kind.ToString(),
                comp.Amount.Currency, comp.Amount.Amount, comp.TryRate, comp.TryAmount)));
            if (comp.IsCash && c.Kind is DirectCompChangeKind.Granted or DirectCompChangeKind.Approved)
            {
                db.Set<OutboxMessage>().Add(serializer.ToOutbox(new CashCompGrantedV1(
                    Guid.NewGuid(), c.Audit.CorrelationId, c.At, comp.TenantId, c.Audit, comp.Id, comp.PlayerId, comp.Kind.ToString(),
                    comp.Amount.Currency, comp.Amount.Amount, comp.TryRate, comp.TryAmount,
                    c.Kind == DirectCompChangeKind.Approved ? c.Audit.Actor.Value : null)));
            }
        }
    }

    private void Publish(TenantId tenantId, IEnumerable<LoyaltyChange> changes)
    {
        foreach (var c in changes)
        {
            db.Set<OutboxMessage>().Add(serializer.ToOutbox(
                new LoyaltyChangedV1(c.Id, c.Audit.CorrelationId, c.At, tenantId, c.Audit, c.PlayerId == Guid.Empty ? null : c.PlayerId, c.Kind.ToString(), c.Detail)));
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<LoyaltyDbContext>
{
    public LoyaltyDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LoyaltyDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", LoyaltyDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
