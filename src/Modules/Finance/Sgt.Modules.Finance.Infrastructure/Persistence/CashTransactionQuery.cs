using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

/// <summary>Resmi rapor kaynağı (Spec 081): yalnız onaylı, nakit araçlı BuyIn/CashOut hareketleri; tutarlı okuma (RepeatableRead), eşik süzgeci SQL'de.</summary>
internal sealed class CashTransactionQuery(FinanceDbContext db) : ICashTransactionQuery
{
    private static readonly string[] Kinds = [nameof(AccountTransactionKind.BuyIn), nameof(AccountTransactionKind.CashOut)];

    public async Task<IReadOnlyList<CashTransactionRow>> AtOrAbove(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, IReadOnlyList<CashThreshold> thresholds, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (thresholds.Count == 0 || take <= 0)
        {
            return [];
        }

        var tenant = tenantId.Value;
        var approved = nameof(DecisionStatus.Approved);
        var cash = nameof(Instrument.Cash);
        var buyIn = nameof(AccountTransactionKind.BuyIn);
        var limits = thresholds.GroupBy(t => t.Currency).ToDictionary(g => g.Key, g => g.Min(t => t.MinAmount));
        var currencies = limits.Keys.ToArray();
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        // Para birimi başına eşik farklıdır: SQL'de para birimine göre en küçük eşikle daraltılır, tam eşik kontrolü satır başına küçük kümede yapılır (Take'ten önce değil: eşik altı satır sonucu tüketmesin).
        var min = limits.Values.Min();
        var candidates = db.PlayerTransactions.AsNoTracking()
            .Where(t => t.TenantId == tenant && t.Status == approved && t.Instrument == cash && Kinds.Contains(t.Kind) && t.DecidedAt >= from && t.DecidedAt < to
                && currencies.Contains(t.Currency) && t.Amount >= min);
        var page = new List<CashTransactionRow>();
        DateTimeOffset? lastAt = null;
        Guid lastId = Guid.Empty;
        while (page.Count < take)
        {
            var q = candidates;
            if (lastAt is { } at)
            {
                q = q.Where(t => t.DecidedAt > at || (t.DecidedAt == at && t.Id.CompareTo(lastId) > 0));
            }

            var batch = await q.OrderBy(t => t.DecidedAt).ThenBy(t => t.Id).Take(500)
                .Select(t => new { t.Id, t.PlayerId, t.Kind, t.Currency, t.Amount, At = t.DecidedAt!.Value }).ToListAsync(ct);
            if (batch.Count == 0)
            {
                break;
            }

            page.AddRange(batch.Where(b => b.Amount >= limits[b.Currency]).Select(b => new CashTransactionRow(b.Id, b.PlayerId, b.Kind == buyIn, b.Currency, b.Amount, b.At)));
            lastAt = batch[^1].At;
            lastId = batch[^1].Id;
            if (batch.Count < 500)
            {
                break;
            }
        }

        await consistent.CommitAsync(ct);
        return page.Take(take).ToList();
    }

    public async Task<IReadOnlyList<CashDayTotals>> DailyTotals(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var zone = BusinessCalendar.TimeZone.Id;
        var tenant = tenantId.Value;
        var buyIn = nameof(AccountTransactionKind.BuyIn);
        var cashOut = nameof(AccountTransactionKind.CashOut);
        var approved = nameof(DecisionStatus.Approved);
        var cash = nameof(Instrument.Cash);
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.Database.SqlQuery<DayRow>($"""
            SELECT (decided_at AT TIME ZONE {zone})::date AS "day", currency AS "currency",
                   COALESCE(SUM(amount) FILTER (WHERE kind = {buyIn}), 0) AS "cash_in",
                   COALESCE(SUM(amount) FILTER (WHERE kind = {cashOut}), 0) AS "cash_out",
                   COUNT(*)::int AS "transactions"
            FROM finance.player_account_transactions
            WHERE tenant_id = {tenant} AND status = {approved} AND instrument = {cash} AND kind IN ({buyIn}, {cashOut}) AND decided_at >= {from} AND decided_at < {to}
            GROUP BY 1, 2 ORDER BY 1, 2
            """).ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows.Select(r => new CashDayTotals(r.Day, r.Currency.Trim(), r.CashIn, r.CashOut, r.Transactions)).ToList();
    }

    internal sealed class DayRow
    {
        public DateOnly Day { get; set; }

        public string Currency { get; set; } = string.Empty;

        public decimal CashIn { get; set; }

        public decimal CashOut { get; set; }

        public int Transactions { get; set; }
    }
}
