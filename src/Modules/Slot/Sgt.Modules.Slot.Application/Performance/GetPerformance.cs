using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Machines;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Performance;

public sealed record GetPerformanceQuery(TenantId TenantId, DateOnly From, DateOnly To, Guid? MachineId = null);

/// <summary>Bir makinenin bir iş gününe (KKTC saati) düşen faaliyeti ve türetilmiş performansı.</summary>
public sealed record MachineDayPerformance(
    Guid MachineId, string AssetNumber, string Currency, DateOnly Date, decimal CoinIn, decimal CoinOut, decimal Jackpot, decimal Win,
    long GamesPlayed, decimal Drop, decimal? HoldPercent, decimal TheoreticalWin, decimal Variance);

/// <summary>Para birimi başına toplam; farklı para birimleri toplanmaz.</summary>
public sealed record CurrencyTotal(
    string Currency, decimal CoinIn, decimal CoinOut, decimal Jackpot, decimal Win, long GamesPlayed, decimal Drop, decimal? HoldPercent, decimal TheoreticalWin, decimal Variance);

public sealed record PerformanceReport(IReadOnlyList<MachineDayPerformance> Rows, IReadOnlyList<CurrencyTotal> Totals);

/// <summary>
/// Makine/gün performansı: faaliyet = okuma farkları + düzeltmeler; hold % = kazanç / giren; teorik kazanç = giren × teorik hold.
/// Bir okumanın farkı, okuma anının düştüğü iş gününe yazılır (aralık en çok 31 gün).
/// </summary>
public sealed class GetPerformanceHandler(ISlotMachineRepository machines, IMeterLedger ledger)
    : IQueryHandler<GetPerformanceQuery, Result<PerformanceReport>>
{
    public const int MaxDays = 31;

    public async Task<Result<PerformanceReport>> Handle(GetPerformanceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var days = query.To.DayNumber - query.From.DayNumber + 1;
        if (days is < 1 or > MaxDays)
        {
            return SlotErrors.InvalidRange;
        }

        var from = BusinessDay.For(query.From).Start;
        var to = BusinessDay.For(query.To).End;
        var readings = await ledger.ReadingsBetween(query.TenantId, from, to, query.MachineId, ct);
        var adjustments = await ledger.AdjustmentsBetween(query.TenantId, query.From, query.To, query.MachineId, ct);

        var activity = new Dictionary<(Guid Machine, DateOnly Day), SlotMeters>();
        foreach (var r in readings)
        {
            Add(activity, (r.MachineId, LocalDate(r.Reading.ReadAt)), r.Delta);
        }

        foreach (var a in adjustments)
        {
            Add(activity, (a.MachineId, a.BusinessDate), a.Delta);
        }

        var known = (await machines.List(query.TenantId, 0, ListMachinesHandler.MaxPage * 5, ct)).ToDictionary(m => m.Id);
        var rows = activity
            .Where(a => known.ContainsKey(a.Key.Machine))
            .Select(a => ToRow(known[a.Key.Machine], a.Key.Day, a.Value))
            .OrderBy(r => r.Date).ThenBy(r => r.AssetNumber, StringComparer.Ordinal)
            .ToList();
        var totals = rows.GroupBy(r => r.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).Select(Total).ToList();
        return new PerformanceReport(rows, totals);
    }

    private static DateOnly LocalDate(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, BusinessCalendar.TimeZone).DateTime);

    private static void Add(Dictionary<(Guid, DateOnly), SlotMeters> sums, (Guid, DateOnly) key, SlotMeters delta) =>
        sums[key] = sums.TryGetValue(key, out var current) ? current.Plus(delta) : delta;

    private static MachineDayPerformance ToRow(SlotMachine m, DateOnly day, SlotMeters sum)
    {
        var p = new PerformanceFigures(sum, m.TheoreticalHoldPercent);
        return new MachineDayPerformance(
            m.Id, m.AssetNumber, m.Currency, day, sum.CoinIn, sum.CoinOut, sum.Jackpot, p.Win, sum.GamesPlayed, sum.Drop, p.ActualHoldPercent, p.TheoreticalWin, p.Variance);
    }

    private static CurrencyTotal Total(IGrouping<string, MachineDayPerformance> g)
    {
        var sum = g.Aggregate(SlotMeters.Zero, (s, r) => s.Plus(new SlotMeters(r.CoinIn, r.CoinOut, r.Jackpot, r.GamesPlayed, r.Drop)));
        var theoretical = g.Sum(r => r.TheoreticalWin);
        var win = sum.MachineWin;
        var hold = sum.CoinIn == 0 ? (decimal?)null : decimal.Round(win / sum.CoinIn * 100m, 2, MidpointRounding.AwayFromZero);
        return new CurrencyTotal(g.Key, sum.CoinIn, sum.CoinOut, sum.Jackpot, win, sum.GamesPlayed, sum.Drop, hold, theoretical, win - theoretical);
    }
}
