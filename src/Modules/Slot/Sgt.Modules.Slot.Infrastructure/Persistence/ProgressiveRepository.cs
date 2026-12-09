using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

internal sealed class ProgressiveRepository(SlotDbContext db) : IProgressiveRepository
{
    private readonly Dictionary<Guid, ProgressiveRow> _jackpots = [];
    private readonly Dictionary<Guid, ProgressiveHitRow> _hits = [];

    public async Task<ProgressiveJackpot?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Progressives.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _jackpots[row.Id] = row;
        return ToDomain(row);
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) =>
        db.Progressives.AnyAsync(r => r.TenantId == tenantId.Value && r.Code == code, ct);

    public async Task<IReadOnlyList<ProgressiveJackpot>> List(TenantId tenantId, int take, CancellationToken ct) =>
        (await db.Progressives.AsNoTracking().Where(r => r.TenantId == tenantId.Value).OrderBy(r => r.Code).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();

    public void Add(ProgressiveJackpot j)
    {
        var row = new ProgressiveRow
        {
            TenantId = j.TenantId.Value, Id = j.Id, Code = j.Code, Name = j.Name, Level = j.Level.ToString(), Currency = j.Currency, Seed = j.Seed,
            ContributionPercent = j.ContributionPercent, Ceiling = j.Ceiling, CreatedAt = j.CreatedAt,
        };
        Copy(j, row);
        db.Progressives.Add(row);
        _jackpots[j.Id] = row;
    }

    public void Update(ProgressiveJackpot jackpot)
    {
        if (_jackpots.TryGetValue(jackpot.Id, out var row))
        {
            Copy(jackpot, row);
        }
    }

    public async Task<ProgressiveMovement?> GetMovement(TenantId tenantId, ProgressiveMovementKind kind, Guid requestId, CancellationToken ct)
    {
        var r = await db.ProgressiveMovements.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Kind == kind.ToString() && x.RequestId == requestId, ct);
        return r is null ? null : ToDomain(r);
    }

    public async Task<IReadOnlyList<ProgressiveMovement>> Movements(TenantId tenantId, Guid jackpotId, int take, CancellationToken ct) =>
        (await db.ProgressiveMovements.AsNoTracking().Where(x => x.TenantId == tenantId.Value && x.JackpotId == jackpotId)
            .OrderByDescending(x => x.At).ThenByDescending(x => x.RequestId).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();

    public void AddMovement(ProgressiveMovement m) => db.ProgressiveMovements.Add(new ProgressiveMovementRow
    {
        TenantId = m.TenantId.Value, RequestId = m.RequestId, JackpotId = m.JackpotId, Kind = m.Kind.ToString(), Delta = m.Delta, BalanceAfter = m.BalanceAfter,
        BaseAmount = m.Base, ActorId = m.Audit.Actor.Value, Terminal = m.Audit.Terminal, ReasonCode = m.Audit.Reason.Value, CorrelationId = m.Audit.CorrelationId, At = m.At,
    });

    public async Task<ProgressiveHit?> GetHit(TenantId tenantId, Guid hitId, CancellationToken ct)
    {
        var row = await db.ProgressiveHits.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == hitId, ct);
        if (row is null)
        {
            return null;
        }

        _hits[row.Id] = row;
        return ProgressiveHit.Restore(
            row.Id, new TenantId(row.TenantId), row.JackpotId, row.AssetNumber, row.Note,
            FourEyesDecision.Restore(new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } d ? new UserId(d) : null, row.DecidedAt),
            row.AwardedAmount, row.ExpectedAward, row.RequestedAt, new AuditContext(new UserId(row.RequestedBy), row.RequestedTerminal, ReasonCode.Of(row.RequestedReasonCode), row.RequestedCorrelationId));
    }

    public Task<bool> HasPendingHit(TenantId tenantId, Guid jackpotId, CancellationToken ct) =>
        db.ProgressiveHits.AnyAsync(r => r.TenantId == tenantId.Value && r.JackpotId == jackpotId && r.Status == "Pending", ct);

    public async Task<IReadOnlyList<ProgressiveHit>> ListHits(TenantId tenantId, bool pendingOnly, int take, CancellationToken ct)
    {
        var rows = await db.ProgressiveHits.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && (!pendingOnly || r.Status == "Pending")).OrderByDescending(r => r.RequestedAt).Take(take).ToListAsync(ct);
        return rows.Select(row => ProgressiveHit.Restore(
            row.Id, new TenantId(row.TenantId), row.JackpotId, row.AssetNumber, row.Note,
            FourEyesDecision.Restore(new UserId(row.RequestedBy), Enum.Parse<DecisionStatus>(row.Status), row.DecidedBy is { } d ? new UserId(d) : null, row.DecidedAt),
            row.AwardedAmount, row.ExpectedAward, row.RequestedAt, new AuditContext(new UserId(row.RequestedBy), row.RequestedTerminal, ReasonCode.Of(row.RequestedReasonCode), row.RequestedCorrelationId))).ToList();
    }

    public void AddHit(ProgressiveHit h)
    {
        var row = new ProgressiveHitRow
        {
            TenantId = h.TenantId.Value, Id = h.Id, JackpotId = h.JackpotId, AssetNumber = h.AssetNumber, Note = h.Note, RequestedBy = h.RequestAudit.Actor.Value,
            RequestedAt = h.RequestedAt, ExpectedAward = h.ExpectedAward, RequestedTerminal = h.RequestAudit.Terminal, RequestedReasonCode = h.RequestAudit.Reason.Value, RequestedCorrelationId = h.RequestAudit.CorrelationId,
        };
        CopyHit(h, row);
        db.ProgressiveHits.Add(row);
        _hits[h.Id] = row;
    }

    public void UpdateHit(ProgressiveHit hit)
    {
        if (_hits.TryGetValue(hit.Id, out var row))
        {
            CopyHit(hit, row);
        }
    }

    private static void CopyHit(ProgressiveHit h, ProgressiveHitRow r)
    {
        r.Status = h.Decision.Status.ToString();
        r.AwardedAmount = h.AwardedAmount;
        r.DecidedBy = h.Decision.DecidedBy?.Value;
        r.DecidedAt = h.Decision.DecidedAt;
    }

    private static void Copy(ProgressiveJackpot j, ProgressiveRow r)
    {
        r.Balance = j.Balance;
        r.IsActive = j.IsActive;
    }

    private static ProgressiveJackpot ToDomain(ProgressiveRow r) => ProgressiveJackpot.Restore(
        r.Id, new TenantId(r.TenantId), r.Code, r.Name, Enum.Parse<ProgressiveLevel>(r.Level), r.Currency, r.Seed, r.ContributionPercent, r.Ceiling, r.Balance, r.IsActive, r.CreatedAt);

    private static ProgressiveMovement ToDomain(ProgressiveMovementRow r) => new(
        r.RequestId, new TenantId(r.TenantId), r.JackpotId, Enum.Parse<ProgressiveMovementKind>(r.Kind), r.Delta, r.BalanceAfter, r.BaseAmount,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.At);
}
