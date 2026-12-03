using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class MarkerRepository(FinanceDbContext db, TrackedShifts tracked) : IMarkerRepository
{
    public async Task<Marker?> Get(TenantId tenantId, Guid markerId, CancellationToken ct)
    {
        var row = await db.Markers.Include(m => m.Repayments).AsSplitQuery()
            .SingleOrDefaultAsync(m => m.TenantId == tenantId.Value && m.Id == markerId, ct);
        if (row is null)
        {
            return null;
        }

        var marker = MarkerMapping.ToDomain(row);
        tracked.Markers[marker] = row;
        return marker;
    }

    public Task<bool> RepaymentKeyUsed(TenantId tenantId, Guid repaymentId, CancellationToken ct) =>
        db.Set<MarkerRepaymentRow>().AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Id == repaymentId, ct);

    public void Add(Marker marker) => tracked.Markers[marker] = null;
}

internal static class MarkerMapping
{
    private static AuditContext Audit(Guid actor, string terminal, string reason, Guid correlation) => new(new UserId(actor), terminal, ReasonCode.Of(reason), correlation);

    public static Marker ToDomain(MarkerRow r) =>
        Marker.Restore(
            r.Id, new TenantId(r.TenantId), r.PlayerId, r.ShiftId, r.Currency, r.Amount, r.DueDate, r.Note,
            Audit(r.RequestedBy, r.Terminal, r.ReasonCode, r.CorrelationId), r.RequestedAt,
            FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
                ? Audit(who, terminal, reason, correlation)
                : null,
            r.IssueTransactionId,
            r.Repayments.OrderBy(p => p.OccurredAt).ThenBy(p => p.Id).Select(p => new MarkerRepayment(
                p.Id, p.TransactionId, Enum.Parse<Instrument>(p.Instrument), p.Amount, p.OutstandingAfter, p.ShiftId, Audit(p.Actor, p.Terminal, p.ReasonCode, p.CorrelationId), p.OccurredAt)));

    /// <summary>Başlığı yazar; geri ödeme satırları yalnız yeni eklenenler için (append-only).</summary>
    public static void CopyTo(Marker m, MarkerRow row)
    {
        row.Id = m.Id;
        row.TenantId = m.TenantId.Value;
        row.PlayerId = m.PlayerId;
        row.ShiftId = m.ShiftId;
        row.Currency = m.Currency;
        row.Amount = m.Amount;
        row.DueDate = m.DueDate;
        row.Note = m.Note;
        row.RequestedAt = m.RequestedAt;
        row.RequestedBy = m.RequestAudit.Actor.Value;
        row.Terminal = m.RequestAudit.Terminal;
        row.ReasonCode = m.RequestAudit.Reason.Value;
        row.CorrelationId = m.RequestAudit.CorrelationId;
        row.Status = m.Decision.Status.ToString();
        row.DecidedBy = m.Decision.DecidedBy?.Value;
        row.DecidedAt = m.Decision.DecidedAt;
        row.DecisionTerminal = m.DecisionAudit?.Terminal;
        row.DecisionReasonCode = m.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = m.DecisionAudit?.CorrelationId;
        row.IssueTransactionId = m.IssueTransactionId;
        row.RepaidAmount = m.Repaid;
        row.RepaymentsCount = m.Repayments.Count;
        row.Repayments.AddRange(m.NewRepayments.Select(p => new MarkerRepaymentRow
        {
            TenantId = m.TenantId.Value, Id = p.Id, MarkerId = m.Id, TransactionId = p.TransactionId, Instrument = p.Instrument.ToString(), Amount = p.Amount, OutstandingAfter = p.OutstandingAfter,
            ShiftId = p.ShiftId, OccurredAt = p.OccurredAt, Actor = p.Audit.Actor.Value, Terminal = p.Audit.Terminal, ReasonCode = p.Audit.Reason.Value,
            CorrelationId = p.Audit.CorrelationId,
        }));
    }

    public static MarkerChangedV1 ToEvent(Marker m, MarkerChange c) => new(
        c.Id, c.Audit.CorrelationId, c.OccurredAt, m.TenantId, c.Audit, m.Id, m.PlayerId, c.Kind.ToString(), m.Currency, m.Amount, m.DueDate,
        c.RepaymentAmount, c.OutstandingAfter, m.ShiftId);
}

internal sealed class DefaultMarkerPolicyProvider : IMarkerPolicyProvider
{
    // Tesis ayarı yönetimi sonraki spec'te; o zamana dek güvenli varsayılan.
    public Task<MarkerPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(MarkerPolicy.Default);
}

internal sealed class MarkerExposureQuery(FinanceDbContext db) : IMarkerExposureQuery
{
    public async Task<decimal> OpenDebt(TenantId tenantId, Guid playerId, string currency, CancellationToken ct) =>
        await db.Markers.AsNoTracking()
            .Where(m => m.TenantId == tenantId.Value && m.PlayerId == playerId && m.Currency == currency && m.Status == nameof(DecisionStatus.Approved))
            .SumAsync(m => (decimal?)(m.Amount - m.RepaidAmount), ct) ?? 0m;
}

internal sealed class MarkerQuery(FinanceDbContext db) : IMarkerQuery
{
    public async Task<IReadOnlyList<MarkerView>> List(TenantId tenantId, MarkerFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.Markers.AsNoTracking().Where(m => m.TenantId == tenantId.Value);
        if (filter.PlayerId is { } player)
        {
            query = query.Where(m => m.PlayerId == player);
        }

        var today = filter.Today;
        query = filter.Status switch
        {
            MarkerListStatus.Pending => query.Where(m => m.Status == "Pending"),
            MarkerListStatus.Rejected => query.Where(m => m.Status == "Rejected"),
            MarkerListStatus.Open => query.Where(m => m.Status == "Approved" && m.RepaidAmount < m.Amount),
            MarkerListStatus.Settled => query.Where(m => m.Status == "Approved" && m.RepaidAmount == m.Amount),
            MarkerListStatus.Overdue => query.Where(m => m.Status == "Approved" && m.RepaidAmount < m.Amount && m.DueDate < today),
            _ => query,
        };

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(m => m.RequestedAt < at || (m.RequestedAt == at && m.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(m => m.RequestedAt).ThenByDescending(m => m.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(m =>
        {
            var approved = m.Status == "Approved";
            var outstanding = approved ? m.Amount - m.RepaidAmount : 0m;
            var status = approved ? (outstanding == 0m ? nameof(MarkerStatus.Settled) : nameof(MarkerStatus.Open)) : m.Status;
            return new MarkerView(
                m.Id, m.PlayerId, m.Currency, m.Amount, m.RepaidAmount, outstanding, m.DueDate, status, approved && outstanding > 0m && m.DueDate < today, m.ShiftId,
                m.Note, m.RequestedAt, m.RequestedBy, m.DecidedBy, m.DecidedAt);
        }).ToList();
    }
}

internal sealed class CryptoPurchaseRepository(FinanceDbContext db, TrackedShifts tracked) : ICryptoPurchaseRepository
{
    public async Task<CryptoPurchase?> Get(TenantId tenantId, Guid purchaseId, CancellationToken ct)
    {
        var row = await db.CryptoPurchases.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == purchaseId, ct);
        if (row is null)
        {
            return null;
        }

        var purchase = CryptoMapping.ToDomain(row);
        tracked.CryptoPurchases[purchase] = row;
        return purchase;
    }

    public Task<bool> ReferenceExists(TenantId tenantId, string network, string txReference, CancellationToken ct) =>
        db.CryptoPurchases.AsNoTracking().AnyAsync(p => p.TenantId == tenantId.Value && p.Network == network && p.TxReference == txReference, ct);

    public void Add(CryptoPurchase purchase) => tracked.CryptoPurchases[purchase] = null;
}

internal static class CryptoMapping
{
    private static AuditContext Audit(Guid actor, string terminal, string reason, Guid correlation) => new(new UserId(actor), terminal, ReasonCode.Of(reason), correlation);

    public static CryptoPurchase ToDomain(CryptoPurchaseRow r) =>
        CryptoPurchase.Restore(
            r.Id, new TenantId(r.TenantId), r.PlayerId, r.ShiftId, Enum.Parse<Instrument>(r.Target), r.Network, r.TxReference ?? string.Empty, r.CryptoAmount, r.Rate,
            r.Currency, r.Amount, r.TryEquivalent, Audit(r.RequestedBy, r.Terminal, r.ReasonCode, r.CorrelationId), r.RequestedAt,
            FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt),
            r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
                ? Audit(who, terminal, reason, correlation)
                : null,
            r.ApprovedTryEquivalent, r.TransactionId);

    public static void CopyTo(CryptoPurchase p, CryptoPurchaseRow row)
    {
        row.Id = p.Id;
        row.TenantId = p.TenantId.Value;
        row.PlayerId = p.PlayerId;
        row.ShiftId = p.ShiftId;
        row.Target = p.Target.ToString();
        row.Network = p.Network;
        row.TxReference = p.TxReference;
        row.CryptoAmount = p.CryptoAmount;
        row.Rate = p.Rate;
        row.Currency = p.Currency;
        row.Amount = p.Amount;
        row.TryEquivalent = p.TryEquivalent;
        row.ApprovedTryEquivalent = p.ApprovedTryEquivalent;
        row.RequestedAt = p.RequestedAt;
        row.RequestedBy = p.RequestAudit.Actor.Value;
        row.Terminal = p.RequestAudit.Terminal;
        row.ReasonCode = p.RequestAudit.Reason.Value;
        row.CorrelationId = p.RequestAudit.CorrelationId;
        row.Status = p.Decision.Status.ToString();
        row.DecidedBy = p.Decision.DecidedBy?.Value;
        row.DecidedAt = p.Decision.DecidedAt;
        row.DecisionTerminal = p.DecisionAudit?.Terminal;
        row.DecisionReasonCode = p.DecisionAudit?.Reason.Value;
        row.DecisionCorrelationId = p.DecisionAudit?.CorrelationId;
        row.TransactionId = p.TransactionId;
    }

    public static CryptoPurchaseChangedV1 ToEvent(CryptoPurchase p, CryptoChange c) => new(
        c.Id, c.Audit.CorrelationId, c.OccurredAt, p.TenantId, c.Audit, p.Id, p.PlayerId, c.Kind.ToString(), p.Network, p.TxReference, p.CryptoAmount, p.Rate,
        p.Currency, p.Amount, c.Kind == CryptoChangeKind.Approved ? p.ApprovedTryEquivalent ?? p.TryEquivalent : p.TryEquivalent, p.Target.ToString(), p.ShiftId);
}

internal sealed class DefaultCryptoPolicyProvider : ICryptoPolicyProvider
{
    public Task<CryptoPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(CryptoPolicy.Default);
}

internal sealed class CryptoPurchaseQuery(FinanceDbContext db) : ICryptoPurchaseQuery
{
    public async Task<IReadOnlyList<CryptoPurchaseView>> List(TenantId tenantId, CryptoPurchaseFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.CryptoPurchases.AsNoTracking().Where(p => p.TenantId == tenantId.Value);
        if (filter.PlayerId is { } player)
        {
            query = query.Where(p => p.PlayerId == player);
        }

        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(p => p.Status == name);
        }

        if (filter.BeforeRequestedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(p => p.RequestedAt < at || (p.RequestedAt == at && p.Id.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(p => p.RequestedAt).ThenByDescending(p => p.Id).Take(filter.Take).ToListAsync(ct);
        return rows.Select(p => new CryptoPurchaseView(
            p.Id, p.PlayerId, p.Network, p.TxReference ?? string.Empty, p.CryptoAmount, p.Rate, p.Currency, p.Amount, p.TryEquivalent, p.ApprovedTryEquivalent, p.Target,
            p.Status, p.ShiftId, p.RequestedAt, p.RequestedBy, p.DecidedBy, p.DecidedAt)).ToList();
    }
}
