using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Infrastructure.Persistence;

/// <summary>
/// Rapor kaynağı (salt okuma): kapanış zamanı [from, to) olan adisyonların ürün satışı, comp ödemesi; dönem sonu stok bakiyesi.
/// Tenant kapsamlı, toplama SQL'de, tek RepeatableRead işlem; indeksler <c>ix_tabs_tenant_closed_at</c>, <c>ix_stock_movements_tenant_at</c>.
/// </summary>
internal sealed class FbReportQuery(FbDbContext db) : IFbReportQuery
{
    public async Task<IReadOnlyList<FbProductSales>> Sales(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var closed = nameof(TabStatus.Closed);
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.Tabs.AsNoTracking()
            .Where(t => t.TenantId == tenant && t.Status == closed && t.ClosedAt >= from && t.ClosedAt < to)
            .SelectMany(t => t.Lines.Select(l => new { t.Currency, l.Name, l.Quantity, l.UnitPrice }))
            .GroupBy(x => new { x.Name, x.Currency })
            .Select(g => new { g.Key.Name, g.Key.Currency, Quantity = g.Sum(x => (decimal)x.Quantity), Amount = g.Sum(x => x.Quantity * x.UnitPrice) })
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows.Select(r => new FbProductSales(r.Name, r.Currency, r.Quantity, r.Amount)).OrderBy(r => r.Product, StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlyList<FbCompTotal>> Comps(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var closed = nameof(TabStatus.Closed);
        var comp = nameof(PaymentMethod.Comp);
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = await db.Tabs.AsNoTracking()
            .Where(t => t.TenantId == tenant && t.Status == closed && t.ClosedAt >= from && t.ClosedAt < to)
            .SelectMany(t => t.Payments.Where(p => p.Method == comp))
            .GroupBy(p => p.Currency)
            .Select(g => new FbCompTotal(g.Key, g.Sum(p => p.Amount)))
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows;
    }

    public async Task<IReadOnlyList<FbStockBalance>> StockAt(TenantId tenantId, DateTimeOffset at, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var after = db.StockMovements.AsNoTracking().Where(m => m.TenantId == tenant && m.At >= at)
            .GroupBy(m => m.StockItemId)
            .Select(g => new { ItemId = g.Key, Quantity = g.Sum(m => m.Quantity) });
        var rows = await db.StockItems.AsNoTracking()
            .Where(i => i.TenantId == tenant)
            .GroupJoin(after, i => i.Id, a => a.ItemId, (i, a) => new { i.Name, i.Unit, i.Balance, Later = a.Select(x => x.Quantity).FirstOrDefault() })
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);
        return rows.Select(r => new FbStockBalance(r.Name, r.Unit, r.Balance - r.Later)).OrderBy(r => r.Item, StringComparer.Ordinal).ToList();
    }
}
