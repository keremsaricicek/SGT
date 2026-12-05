using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

/// <summary>
/// Rapor kaynağı (salt okuma): onaylı oyuncu hesabı hareketleri, onay zamanına göre [from, to), oyuncu/para birimi toplamı SQL'de.
/// Günlük kasa özetiyle aynı süzgeç ve indeks (tenant, decided_at; HandResult dışı, onaylı) kullanılır.
/// </summary>
internal sealed class PlayerAccountReportQuery(FinanceDbContext db) : IPlayerAccountReportQuery
{
    public async Task<IReadOnlyList<PlayerAccountTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var approved = nameof(DecisionStatus.Approved);
        var buyIn = nameof(AccountTransactionKind.BuyIn);
        var markerIssue = nameof(AccountTransactionKind.MarkerIssue);
        var repayment = nameof(AccountTransactionKind.MarkerRepayment);
        var cashOut = nameof(AccountTransactionKind.CashOut);
        var handResult = nameof(AccountTransactionKind.HandResult);
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.PlayerTransactions.AsNoTracking()
            .Where(t => t.TenantId == tenant && t.DecidedAt >= from && t.DecidedAt < to && t.Status == approved && t.Kind != handResult
                && (t.Kind == buyIn || t.Kind == markerIssue || t.Kind == repayment || t.Kind == cashOut))
            .GroupBy(t => new { t.PlayerId, t.Currency })
            .Select(g => new PlayerAccountTotals(
                g.Key.PlayerId, g.Key.Currency,
                g.Where(t => t.Kind == buyIn).Sum(t => t.Amount), g.Where(t => t.Kind == markerIssue).Sum(t => t.Amount),
                g.Where(t => t.Kind == repayment).Sum(t => t.Amount), g.Where(t => t.Kind == cashOut).Sum(t => t.Amount)))
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows;
    }
}
