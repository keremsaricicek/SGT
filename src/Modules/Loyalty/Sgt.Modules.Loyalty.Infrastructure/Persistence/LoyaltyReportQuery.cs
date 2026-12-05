using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

/// <summary>
/// Rapor kaynağı (salt okuma): oyuncu başına comp ve kazanılan puan. Tenant kapsamlı, [from, to) aralığı, SQL'de gruplama, tek RepeatableRead işlem.
/// Comp zamanı = istek zamanı (RequestedAt; Granted/Approved durumlar); indeksler (tenant, status, requested_at) ve (tenant, kind, at).
/// </summary>
internal sealed class PlayerLoyaltyReportQuery(LoyaltyDbContext db) : IPlayerLoyaltyReportQuery
{
    public async Task<IReadOnlyList<PlayerCompRangeTotal>> Comps(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var granted = nameof(DirectCompStatus.Granted);
        var approved = nameof(DirectCompStatus.Approved);
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.DirectComps.AsNoTracking()
            .Where(c => c.TenantId == tenant && (c.Status == granted || c.Status == approved) && c.RequestedAt >= from && c.RequestedAt < to)
            .GroupBy(c => new { c.PlayerId, c.Currency })
            .Select(g => new PlayerCompRangeTotal(g.Key.PlayerId, g.Key.Currency, g.Sum(c => c.Amount)))
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows;
    }

    public async Task<IReadOnlyList<PlayerPointsRangeTotal>> Points(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var earned = nameof(PointsEntryKind.Earned);
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.Set<PointsEntryRow>().AsNoTracking()
            .Where(e => e.TenantId == tenant && e.Kind == earned && e.At >= from && e.At < to)
            .GroupBy(e => e.PlayerId)
            .Select(g => new PlayerPointsRangeTotal(g.Key, g.Sum(e => e.Points)))
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows;
    }
}
