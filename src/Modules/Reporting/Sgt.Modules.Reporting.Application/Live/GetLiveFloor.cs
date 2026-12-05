using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application.Ports;

namespace Sgt.Modules.Reporting.Application.Live;

/// <summary>Canlı salon (büyük TV) okuması — Spec 030. Page/PageSize masa listesini sayfalar.</summary>
public sealed record GetLiveFloorQuery(TenantId TenantId, int Page = 1, int PageSize = 50);

public sealed record LiveTableSummary(int OpenTables, int Seats, int SeatedPlayers, decimal OccupancyPercent);

public sealed record LiveTablePage(int Page, int PageSize, int Total, IReadOnlyList<LiveTableState> Items);

public sealed record LiveSlotStatus(int Total, int Playing, int Idle, int Offline);

/// <summary>Para birimi bazında gün içi sonuç. Hourly*: gün başından geçen saate (en az 1) bölünmüş göstergesel tahmindir.</summary>
public sealed record LiveCurrencyFigures(
    string Currency, decimal LiveResult, decimal SlotResult, decimal ProfitLoss, decimal ChipSales, decimal HourlyWinEstimate, decimal HourlyDropEstimate);

public sealed record LiveCageStatus(int ShiftsOpen, int ShiftsClosed, int Reversals, int RetryableHandResults, IReadOnlyList<CageCurrencyTotals> Currencies);

/// <summary>UpdatedAt: verinin hesaplandığı an; IsStale: kaynak hatası yüzünden eski ya da 60 sn'den eski.</summary>
public sealed record LiveFloorView(
    DateOnly Date, DateTimeOffset UpdatedAt, int AgeSeconds, bool IsStale, bool FloorAvailable, LiveTableSummary Tables, LiveTablePage TablePage,
    LiveSlotStatus Slots, IReadOnlyList<LiveCurrencyFigures> Figures, LiveCageStatus Cage);

public sealed class GetLiveFloorHandler(
    ILiveFloorSource floor, IDailyFloorQuery dailyFloor, IDailyCageQuery dailyCage, ReportCache cache, IClock clock)
    : IQueryHandler<GetLiveFloorQuery, LiveFloorView>
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(60);
    public const int MaxPageSize = 100;

    public async Task<LiveFloorView> Handle(GetLiveFloorQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var cached = await cache.GetOrCompute($"live:{query.TenantId.Value:N}", Ttl, c => Compose(query.TenantId, c), ct);
        var core = cached.Value;
        var now = clock.UtcNow;
        var age = Math.Max(0, (int)(now - cached.UpdatedAt).TotalSeconds);
        var tables = core.Floor?.OpenTables.OrderBy(t => t.TableCode, StringComparer.Ordinal).ToList() ?? [];
        var seats = tables.Sum(t => t.Seats);
        var players = tables.Sum(t => t.Players);
        var snap = core.Floor;
        return new LiveFloorView(
            core.Date,
            cached.UpdatedAt,
            age,
            cached.IsFallback || now - cached.UpdatedAt > StaleAfter,
            snap is not null,
            new LiveTableSummary(tables.Count, seats, players, seats == 0 ? 0m : decimal.Round(players * 100m / seats, 1)),
            new LiveTablePage(page, pageSize, tables.Count, tables.Skip((page - 1) * pageSize).Take(pageSize).ToList()),
            new LiveSlotStatus(snap?.SlotsTotal ?? 0, snap?.SlotsPlaying ?? 0, snap?.SlotsIdle ?? 0, snap?.SlotsOffline ?? 0),
            core.Figures,
            core.Cage);
    }

    private async Task<Core> Compose(TenantId tenantId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var day = BusinessDay.For(clock.LocalToday());
        var snapshot = await floor.Snapshot(tenantId, ct);
        var daily = await dailyFloor.For(tenantId, day, ct);
        var cage = await dailyCage.For(tenantId, day, ct);
        var hours = Math.Max(1d, (now - day.Start).TotalHours);
        var figures = DayFigures.ByCurrency(daily, cage)
            .Select(f => new LiveCurrencyFigures(
                f.Currency, f.Live, f.Slot, f.Live + f.Slot, f.ChipSales,
                decimal.Round((f.Live + f.Slot) / (decimal)hours, 2), decimal.Round(f.ChipSales / (decimal)hours, 2)))
            .ToList();
        return new Core(day.Date, snapshot, figures, new LiveCageStatus(cage.ShiftsOpen, cage.ShiftsClosed, cage.Reversals, cage.RetryableHandResults, cage.Currencies));
    }

    private sealed record Core(DateOnly Date, LiveFloorSnapshot? Floor, IReadOnlyList<LiveCurrencyFigures> Figures, LiveCageStatus Cage);
}

/// <summary>Günlük özetlerden para birimi bazında canlı sonuç, slot sonucu ve çip satışı.</summary>
internal static class DayFigures
{
    public sealed record Figure(string Currency, decimal Live, decimal Slot, decimal ChipSales);

    public static IReadOnlyList<Figure> ByCurrency(DailyFloorSummary floor, DailyCageSummary cage)
    {
        var currencies = floor.Live.Select(l => l.Currency)
            .Concat(floor.Slots.Select(s => s.Currency))
            .Concat(cage.Currencies.Select(c => c.Currency))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        return currencies.Select(c => new Figure(
            c,
            floor.Live.Where(l => l.Currency == c).Sum(l => l.CasinoResult),
            floor.Slots.Where(s => s.Currency == c).Sum(s => s.MachineWin),
            cage.Currencies.Where(x => x.Currency == c).Sum(x => x.ChipSales))).ToList();
    }
}
