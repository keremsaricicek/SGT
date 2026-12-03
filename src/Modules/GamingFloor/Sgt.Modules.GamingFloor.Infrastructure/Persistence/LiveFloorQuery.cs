using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence;

/// <summary>Canlı salon okuması: yalnız açık masa oturumları, süren rating'ler ve son pencere okumaları (Spec 030).</summary>
internal sealed class LiveFloorQuery(FloorDbContext db, IClock clock) : ILiveFloorQuery
{
    private const int MaxSeats = 12; // rating koltuk sınırı (1–12)

    public async Task<LiveTablePageResult> OpenTables(TenantId tenantId, int page, int pageSize, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var open = db.Tables.AsNoTracking().Where(t => t.TenantId == tenant && t.Sessions.Any(s => s.ClosedAt == null));

        var total = await open.CountAsync(ct);
        var tables = await open.OrderBy(t => t.Code).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(t => new { t.Id, t.Code, t.Currency }).ToListAsync(ct);
        var ids = tables.Select(t => t.Id).ToList();

        var running = await db.Ratings.AsNoTracking()
            .Where(r => r.TenantId == tenant && r.FinishedAt == null && ids.Contains(r.TableId))
            .GroupBy(r => r.TableId)
            .Select(g => new { TableId = g.Key, Players = g.Count(), Chips = g.Sum(r => r.ChipsInFront), Played = g.Sum(r => r.TotalBet) })
            .ToDictionaryAsync(x => x.TableId, ct);

        var items = tables.Select(t => running.TryGetValue(t.Id, out var r)
            ? new LiveTableRow(t.Code, t.Currency, MaxSeats, r.Players, r.Chips, r.Played)
            : new LiveTableRow(t.Code, t.Currency, MaxSeats, 0, 0m, 0m)).ToList();
        return new LiveTablePageResult(total, items);
    }

    public async Task<LiveSlotCounts> Slots(TenantId tenantId, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var since = clock.UtcNow - ILiveFloorQuery.SlotWindow;
        var states = await db.SlotMachines.AsNoTracking()
            .Where(m => m.TenantId == tenant)
            .Select(m => db.MeterReadings.Any(r => r.MachineId == m.Id && r.ReadAt >= since && r.DeltaCoinIn > 0) ? 0
                : m.LastReadAt >= since ? 1 : 2)
            .GroupBy(s => s)
            .Select(g => new { State = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        int Of(int state) => states.Where(s => s.State == state).Sum(s => s.Count);
        return new LiveSlotCounts(states.Sum(s => s.Count), Of(0), Of(1), Of(2));
    }
}
