using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Infrastructure.Persistence;

internal sealed class TitoRepository(SlotDbContext db) : ITitoRepository
{
    private readonly Dictionary<Guid, TitoTicketRow> _tracked = [];

    public async Task<TitoTicket?> Get(TenantId tenantId, Guid id, CancellationToken ct) =>
        Track(await db.TitoTickets.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct));

    public async Task<TitoTicket?> GetByValidation(TenantId tenantId, string validationNumber, CancellationToken ct) =>
        Track(await db.TitoTickets.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.ValidationNumber == validationNumber, ct));

    public async Task<IReadOnlyList<TitoTicket>> List(TenantId tenantId, TitoStatus? status, int take, CancellationToken ct)
    {
        var name = status?.ToString();
        return (await db.TitoTickets.AsNoTracking().Where(r => r.TenantId == tenantId.Value && (name == null || r.Status == name))
            .OrderByDescending(r => r.IssuedAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<TitoTicket>> ListDueForExpiry(TenantId tenantId, DateTimeOffset now, int take, CancellationToken ct)
    {
        var rows = await db.TitoTickets.Where(r => r.TenantId == tenantId.Value && r.Status == "Issued" && r.ExpiresAt <= now)
            .OrderBy(r => r.ExpiresAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct);
        return rows.Select(r => Track(r)!).ToList();
    }

    public async Task<IReadOnlyList<TitoSummaryRow>> Summarize(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken ct)
    {
        var groups = await db.TitoTickets.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.IssuedAt >= from && r.IssuedAt < to)
            .GroupBy(r => new { r.Currency, r.Status, Overdue = r.ExpiresAt <= now })
            .Select(g => new { g.Key.Currency, g.Key.Status, g.Key.Overdue, Count = g.LongCount(), Amount = g.Sum(r => r.Amount) })
            .ToListAsync(ct);
        return groups.Select(g => new TitoSummaryRow(g.Currency, Enum.Parse<TitoStatus>(g.Status), g.Overdue, g.Count, g.Amount)).ToList();
    }

    public void Add(TitoTicket t)
    {
        var row = new TitoTicketRow
        {
            TenantId = t.TenantId.Value, Id = t.Id, ValidationNumber = t.ValidationNumber, AssetNumber = t.AssetNumber, Currency = t.Amount.Currency, Amount = t.Amount.Amount,
            IssuedAt = t.IssuedAt, ExpiresAt = t.ExpiresAt, IssuedBy = t.IssueAudit.Actor.Value, IssueTerminal = t.IssueAudit.Terminal, IssueReasonCode = t.IssueAudit.Reason.Value,
            IssueCorrelationId = t.IssueAudit.CorrelationId,
        };
        Copy(t, row);
        db.TitoTickets.Add(row);
        _tracked[t.Id] = row;
    }

    public void Update(TitoTicket ticket)
    {
        if (_tracked.TryGetValue(ticket.Id, out var row))
        {
            Copy(ticket, row);
        }
    }

    private TitoTicket? Track(TitoTicketRow? row)
    {
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    private static void Copy(TitoTicket t, TitoTicketRow r)
    {
        r.Status = t.Status.ToString();
        r.RedeemBy = t.RedeemAudit?.Actor.Value;
        r.RedeemTerminal = t.RedeemAudit?.Terminal;
        r.RedeemReasonCode = t.RedeemAudit?.Reason.Value;
        r.RedeemCorrelationId = t.RedeemAudit?.CorrelationId;
        r.RedeemRequestedAt = t.RedeemRequestedAt;
        r.PaidAt = t.PaidAt;
        r.MachineAsset = t.MachineAsset;
        r.MachineRedeemedAt = t.MachineRedeemedAt;
        r.VoidNote = t.VoidNote;
        r.VoidRequestedBy = t.VoidAudit?.Actor.Value;
        r.VoidTerminal = t.VoidAudit?.Terminal;
        r.VoidReasonCode = t.VoidAudit?.Reason.Value;
        r.VoidCorrelationId = t.VoidAudit?.CorrelationId;
        r.VoidDecision = t.VoidDecision?.Status.ToString();
        r.VoidDecidedBy = t.VoidDecision?.DecidedBy?.Value;
        r.VoidDecidedAt = t.VoidDecision?.DecidedAt;
        r.VoidDecidedTerminal = t.VoidDecisionAudit?.Terminal;
        r.VoidDecidedReasonCode = t.VoidDecisionAudit?.Reason.Value;
        r.VoidDecidedCorrelationId = t.VoidDecisionAudit?.CorrelationId;
        r.ExpiredAt = t.ExpiredAt;
        r.RedeemDecision = t.RedeemDecision?.Status.ToString();
        r.RedeemDecidedBy = t.RedeemDecision?.DecidedBy?.Value;
        r.RedeemDecidedAt = t.RedeemDecision?.DecidedAt;
        r.RedeemDecidedTerminal = t.RedeemDecisionAudit?.Terminal;
        r.RedeemDecidedReasonCode = t.RedeemDecisionAudit?.Reason.Value;
        r.RedeemDecidedCorrelationId = t.RedeemDecisionAudit?.CorrelationId;
    }

    private static TitoTicket ToDomain(TitoTicketRow r)
    {
        var voidDecision = r.VoidRequestedBy is { } by
            ? FourEyesDecision.Restore(new UserId(by), Enum.Parse<DecisionStatus>(r.VoidDecision!), r.VoidDecidedBy is { } d ? new UserId(d) : null, r.VoidDecidedAt)
            : null;
        return TitoTicket.Restore(
            r.Id, new TenantId(r.TenantId), r.ValidationNumber, r.AssetNumber, Money.Of(r.Amount, r.Currency), r.IssuedAt, r.ExpiresAt,
            OpsMapping.Audit(r.IssuedBy, r.IssueTerminal, r.IssueReasonCode, r.IssueCorrelationId), Enum.Parse<TitoStatus>(r.Status),
            OpsMapping.AuditOrNull(r.RedeemBy, r.RedeemTerminal, r.RedeemReasonCode, r.RedeemCorrelationId), r.RedeemRequestedAt, r.PaidAt, r.MachineAsset, r.MachineRedeemedAt,
            r.VoidNote, voidDecision, OpsMapping.AuditOrNull(r.VoidRequestedBy, r.VoidTerminal, r.VoidReasonCode, r.VoidCorrelationId), 
            OpsMapping.AuditOrNull(r.VoidDecidedBy, r.VoidDecidedTerminal, r.VoidDecidedReasonCode, r.VoidDecidedCorrelationId), r.ExpiredAt,
            r.RedeemBy is { } rb && r.RedeemDecision is not null
                ? FourEyesDecision.Restore(new UserId(rb), Enum.Parse<DecisionStatus>(r.RedeemDecision), r.RedeemDecidedBy is { } rd ? new UserId(rd) : null, r.RedeemDecidedAt)
                : null,
            OpsMapping.AuditOrNull(r.RedeemDecidedBy, r.RedeemDecidedTerminal, r.RedeemDecidedReasonCode, r.RedeemDecidedCorrelationId));
    }
}
