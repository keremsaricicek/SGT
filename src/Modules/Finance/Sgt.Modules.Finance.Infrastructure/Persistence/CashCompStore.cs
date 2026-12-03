using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

internal sealed class CashCompPayoutRepository(FinanceDbContext db, TrackedShifts tracked) : ICashCompPayoutRepository
{
    public Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct) =>
        db.CashCompPayouts.AsNoTracking().AnyAsync(p => p.TenantId == tenantId.Value && p.CompId == compId, ct);

    public async Task<CashCompPayout?> Get(TenantId tenantId, Guid compId, CancellationToken ct)
    {
        var row = await db.CashCompPayouts.SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.CompId == compId, ct);
        if (row is null)
        {
            return null;
        }

        var payout = CashCompMapping.ToDomain(row);
        tracked.Payouts[payout] = row;
        return payout;
    }

    public void Add(CashCompPayout payout) => tracked.Payouts[payout] = null;
}

internal static class CashCompMapping
{
    private static AuditContext? Audit(Guid? by, string? terminal, string? reason, Guid? correlation) =>
        by is { } actor && terminal is not null && reason is not null && correlation is { } c
            ? new AuditContext(new UserId(actor), terminal, ReasonCode.Of(reason), c)
            : null;

    public static CashCompPayout ToDomain(CashCompPayoutRow r) =>
        CashCompPayout.Restore(
            new TenantId(r.TenantId), r.CompId, r.PlayerId, r.Kind, Money.Of(r.Amount, r.Currency), r.TryRate, r.TryAmount, r.ApprovedBy,
            new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId), r.GrantedAt, r.ReceivedAt,
            Enum.Parse<CashCompPayoutStatus>(r.Status), r.ShiftId, Audit(r.RequestedBy, r.RequestTerminal, r.RequestReasonCode, r.RequestCorrelationId), r.RequestedAt,
            Audit(r.PaidBy, r.PaidTerminal, r.PaidReasonCode, r.PaidCorrelationId), r.PaidAt, r.PaidTransactionId);

    /// <summary>Değer alanları yalnız ilk yazımda; sonrasında yalnız durum ve ödeme/karar alanları (tetikleyici de bunu zorlar).</summary>
    public static void CopyTo(CashCompPayout p, CashCompPayoutRow row)
    {
        row.TenantId = p.TenantId.Value;
        row.CompId = p.CompId;
        row.PlayerId = p.PlayerId;
        row.Kind = p.Kind;
        row.Currency = p.Amount.Currency;
        row.Amount = p.Amount.Amount;
        row.TryRate = p.TryRate;
        row.TryAmount = p.TryAmount;
        row.ApprovedBy = p.ApprovedBy;
        row.ActorId = p.Audit.Actor.Value;
        row.Terminal = p.Audit.Terminal;
        row.ReasonCode = p.Audit.Reason.Value;
        row.CorrelationId = p.Audit.CorrelationId;
        row.GrantedAt = p.GrantedAt;
        row.ReceivedAt = p.ReceivedAt;
        row.Status = p.Status.ToString();
        row.ShiftId = p.ShiftId;
        row.RequestedBy = p.RequestAudit?.Actor.Value;
        row.RequestTerminal = p.RequestAudit?.Terminal;
        row.RequestReasonCode = p.RequestAudit?.Reason.Value;
        row.RequestCorrelationId = p.RequestAudit?.CorrelationId;
        row.RequestedAt = p.RequestedAt;
        row.PaidBy = p.PaidAudit?.Actor.Value;
        row.PaidTerminal = p.PaidAudit?.Terminal;
        row.PaidReasonCode = p.PaidAudit?.Reason.Value;
        row.PaidCorrelationId = p.PaidAudit?.CorrelationId;
        row.PaidAt = p.PaidAt;
        row.PaidTransactionId = p.PaidTransactionId;
    }

    public static CashCompPayoutChangedV1 ToEvent(CashCompPayout p, CashCompChange c) => new(
        c.Id, c.Audit.CorrelationId, c.OccurredAt, p.TenantId, c.Audit, p.CompId, p.PlayerId, c.Kind.ToString(), p.Amount.Currency, p.Amount.Amount, p.TryAmount, c.ShiftId);
}

internal sealed class DefaultCompPayoutPolicyProvider : ICompPayoutPolicyProvider
{
    public Task<CompPayoutPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(CompPayoutPolicy.Default);
}

internal sealed class CashCompPayoutQuery(FinanceDbContext db) : ICashCompPayoutQuery
{
    public async Task<IReadOnlyList<CashCompPayoutView>> List(TenantId tenantId, CashCompPayoutFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.CashCompPayouts.AsNoTracking().Where(p => p.TenantId == tenantId.Value);
        if (filter.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(p => p.Status == name);
        }

        if (filter.BeforeGrantedAt is { } at && filter.BeforeId is { } beforeId)
        {
            query = query.Where(p => p.GrantedAt < at || (p.GrantedAt == at && p.CompId.CompareTo(beforeId) < 0));
        }

        var rows = await query.OrderByDescending(p => p.GrantedAt).ThenByDescending(p => p.CompId).Take(filter.Take).ToListAsync(ct);
        return rows.Select(p => new CashCompPayoutView(
            p.CompId, p.PlayerId, p.Kind, p.Currency, p.Amount, p.TryAmount, p.Status, p.ShiftId, p.GrantedAt, p.RequestedBy, p.PaidBy, p.PaidAt)).ToList();
    }

    public async Task<decimal> PaidTotalTryBy(TenantId tenantId, UserId cashier, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.CashCompPayouts.AsNoTracking()
            .Where(p => p.TenantId == tenantId.Value && p.Status == nameof(CashCompPayoutStatus.Paid) && p.RequestedBy == cashier.Value && p.PaidAt >= from && p.PaidAt < to)
            .SumAsync(p => (decimal?)p.TryAmount, ct) ?? 0m;
}

internal sealed class FinanceInbox(FinanceDbContext db, IClock clock) : EfInbox<FinanceDbContext>(db, clock), IFinanceInbox;
