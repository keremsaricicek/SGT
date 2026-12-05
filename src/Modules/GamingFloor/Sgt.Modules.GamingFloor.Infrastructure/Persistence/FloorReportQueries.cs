using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence;

/// <summary>
/// Rapor kaynağı sorguları (salt okuma). Tenant kapsamlı, [from, to) bitiş zamanı aralığı, toplama SQL'de, tek RepeatableRead işlem;
/// <c>ix_ratings_tenant_finished_at</c> indeksi kullanılır. Gün/saat sınırı iş takvimi saat dilimindedir (PostgreSQL AT TIME ZONE);
/// bu dönüşüm EF'te çevrilemediği için parametreli ham SQL kullanılır (kimlik/tutar değerleri yalnız parametredir).
/// </summary>
internal sealed class PlayerPlayQuery(FloorDbContext db) : IPlayerPlayQuery
{
    public async Task<IReadOnlyList<PlayerPlayTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var (start, end) = (from.ToUniversalTime(), to.ToUniversalTime());
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.Database.SqlQuery<PlayRow>($"""
            SELECT player_id, currency,
                COUNT(DISTINCT (finished_at AT TIME ZONE 'Asia/Famagusta')::date)::int AS days_played,
                COALESCE(SUM(theoretical_win), 0) AS theo,
                COALESCE(SUM(player_result), 0) AS result,
                COALESCE(SUM(COALESCE(average_bet, 0) * hands_per_hour * EXTRACT(EPOCH FROM (finished_at - started_at)) / 3600.0), 0) AS wager
            FROM gaming_floor.ratings
            WHERE tenant_id = {tenant} AND finished_at >= {start} AND finished_at < {end}
            GROUP BY player_id, currency
            """).ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows.Select(r => new PlayerPlayTotals(r.PlayerId, r.Currency, r.DaysPlayed, r.Theo, decimal.Round(r.Wager, 2), r.Result))
            .OrderBy(r => r.PlayerId).ThenBy(r => r.Currency, StringComparer.Ordinal).ToList();
    }

    internal sealed record PlayRow(Guid PlayerId, string Currency, int DaysPlayed, decimal Theo, decimal Result, decimal Wager);
}

internal sealed class TableHourlyQuery(FloorDbContext db) : ITableHourlyQuery
{
    public async Task<IReadOnlyList<TableHourTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var (start, end) = (from.ToUniversalTime(), to.ToUniversalTime());
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.Database.SqlQuery<HourRow>($"""
            SELECT (finished_at AT TIME ZONE 'Asia/Famagusta')::date AS day,
                EXTRACT(HOUR FROM finished_at AT TIME ZONE 'Asia/Famagusta')::int AS hour,
                table_code, currency, COUNT(*)::int AS ratings,
                COALESCE(SUM(theoretical_win), 0) AS theo, COALESCE(SUM(player_result), 0) AS result
            FROM gaming_floor.ratings
            WHERE tenant_id = {tenant} AND finished_at >= {start} AND finished_at < {end}
            GROUP BY 1, 2, table_code, currency
            """).ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows.Select(r => new TableHourTotals(DateOnly.FromDateTime(r.Day), r.Hour, r.TableCode, r.Currency, r.Ratings, r.Theo, -r.Result)).ToList();
    }

    internal sealed record HourRow(DateTime Day, int Hour, string TableCode, string Currency, int Ratings, decimal Theo, decimal Result);
}
