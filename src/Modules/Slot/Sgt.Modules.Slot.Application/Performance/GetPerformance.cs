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

    /// <summary>Makine×gün satırı üst sınırı; aşılırsa sessizce kesmek yerine hata döner.</summary>
    public int MaxResultRows { get; init; } = 20000;

    public async Task<Result<PerformanceReport>> Handle(GetPerformanceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var days = query.To.DayNumber - query.From.DayNumber + 1;
        if (days is < 1 or > MaxDays)
        {
            return SlotErrors.InvalidRange;
        }

        // Her iş günü için veritabanında makine başına GROUP BY (en çok 31 sorgu); satırlar belleğe çekilmez.
        var activity = new Dictionary<(Guid Machine, DateOnly Day), SlotMeters>();
        for (var day = query.From; day <= query.To; day = day.AddDays(1))
        {
            var window = BusinessDay.For(day);
            foreach (var sum in await ledger.SumReadingDeltas(query.TenantId, window.Start, window.End, query.MachineId, ct))
            {
                Add(activity, (sum.MachineId, day), sum.Sum);
            }

            if (activity.Count > MaxResultRows)
            {
                return SlotErrors.ResultTooLarge;
            }
        }

        foreach (var a in await ledger.SumAdjustments(query.TenantId, query.From, query.To, query.MachineId, ct))
        {
            Add(activity, (a.MachineId, a.Day), a.Sum);
        }

        if (activity.Count > MaxResultRows)
        {
            return SlotErrors.ResultTooLarge;
        }

        var known = (await machines.GetMany(query.TenantId, activity.Keys.Select(k => k.Machine).Distinct().ToList(), ct)).ToDictionary(m => m.Id);
        var rows = activity
            .Where(a => known.ContainsKey(a.Key.Machine))
            .Select(a => ToRow(known[a.Key.Machine], a.Key.Day, a.Value))
            .OrderBy(r => r.Date).ThenBy(r => r.AssetNumber, StringComparer.Ordinal)
            .ToList();
        var totals = rows.GroupBy(r => r.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).Select(Total).ToList();
        return new PerformanceReport(rows, totals);
    }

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
