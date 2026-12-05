using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using static Sgt.Modules.Reporting.Application.Reports.ReportFormat;

namespace Sgt.Modules.Reporting.Application.Reports;

/// <summary>Gün başına tek sözleşme sorgusu (özet önceden hesaplanmıştır); satır başına sorgu yoktur.</summary>
public sealed class CageReport(IDailyCageQuery cage) : IReportDefinition
{
    public string Code => "cage";

    public string Permission => "report.cage:view";

    public string Title => "Kasa raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Gün"), new("currency", "Para birimi"), new("chipSales", "Çip satışı", true), new("chipRedemptions", "Çip bozdurma", true),
        new("net", "Net", true), new("foreignBought", "Döviz alım", true), new("foreignSold", "Döviz satım", true), new("closingVariance", "Kapanış farkı", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var day in range.Days())
        {
            var summary = await cage.For(tenantId, day, ct);
            rows.AddRange(summary.Currencies.OrderBy(c => c.Currency, StringComparer.Ordinal).Select(c => (IReadOnlyList<string>)
            [
                Day(day.Date), c.Currency, Num(c.ChipSales), Num(c.ChipRedemptions), Num(c.ChipSales - c.ChipRedemptions),
                Num(c.ForeignBought), Num(c.ForeignSold), Num(c.ClosingVariance),
            ]));
        }

        return new ReportData(rows);
    }
}

/// <summary>
/// Drop = oyuncu hesabı buy-in toplamı (nakit buy-in + marker verilen). Çip satışı drop sayılmaz. TANIM SAHİBE SORULDU (docs/denetim/2026-12-04-rapor-kaynaklari.md):
/// Contracts'ta ayrı drop sayımı yoktur. Hold = casino sonucu / drop. Canlı oyun sonucu para birimi bazındadır.
/// </summary>
public sealed class DropHoldReport(IDailyCageQuery cage, IDailyFloorQuery floor) : IReportDefinition
{
    public string Code => "drop-hold";

    public string Permission => "report.cage:view";

    public string Title => "Drop / Hold raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Gün"), new("currency", "Para birimi"), new("drop", "Drop (buy-in: nakit + marker)", true), new("result", "Casino sonucu", true), new("holdPct", "Hold %", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var day in range.Days())
        {
            var drops = ((await cage.For(tenantId, day, ct)).Flows ?? []).ToDictionary(f => f.Currency, f => f.AccountBuyIns + f.MarkersIssued, StringComparer.Ordinal);
            var results = (await floor.For(tenantId, day, ct)).Live.ToDictionary(l => l.Currency, l => l.CasinoResult, StringComparer.Ordinal);
            foreach (var currency in drops.Keys.Union(results.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var drop = drops.GetValueOrDefault(currency);
                var result = results.GetValueOrDefault(currency);
                rows.Add([Day(day.Date), currency, Num(drop), Num(result), Percent(result, drop)]);
            }
        }

        return new ReportData(rows);
    }
}

/// <summary>Masa performansı saat bazında (biten rating'in bitiş saatine göre; masa kodu ve para birimi kırılımı). Tek sözleşme sorgusu.</summary>
public sealed class TablePerformanceReport(ITableHourlyQuery hourly) : IReportDefinition
{
    public string Code => "table-performance";

    public string Permission => "report.live:view";

    public string Title => "Masa performansı (saatlik)";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Gün"), new("hour", "Saat"), new("table", "Masa"), new("currency", "Para birimi"), new("ratings", "Biten rating", true),
        new("theoreticalWin", "Teorik kazanç", true), new("casinoResult", "Casino sonucu", true), new("deviation", "Sapma (sonuç − teorik)", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var totals = await hourly.ForRange(tenantId, range.FromInstant, range.ToInstant, ct);
        return new ReportData(totals
            .OrderBy(t => t.Day).ThenBy(t => t.Hour).ThenBy(t => t.TableCode, StringComparer.Ordinal).ThenBy(t => t.Currency, StringComparer.Ordinal)
            .Select(t => (IReadOnlyList<string>)
            [
                Day(t.Day), $"{t.Hour:00}:00", t.TableCode, t.Currency, Num(t.Ratings), Num(t.TheoreticalWin), Num(t.CasinoResult), Num(t.CasinoResult - t.TheoreticalWin),
            ])
            .ToList());
    }
}

public sealed class SlotPerformanceReport(IDailyFloorQuery floor) : IReportDefinition
{
    public string Code => "slot-performance";

    public string Permission => "report.slot:view";

    public string Title => "Slot performansı";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Gün"), new("currency", "Para birimi"), new("coinIn", "Giren", true), new("machineWin", "Makine kazancı", true), new("holdPct", "Hold %", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var day in range.Days())
        {
            var summary = await floor.For(tenantId, day, ct);
            rows.AddRange(summary.Slots.OrderBy(s => s.Currency, StringComparer.Ordinal).Select(s => (IReadOnlyList<string>)
                [Day(day.Date), s.Currency, Num(s.CoinIn), Num(s.MachineWin), Percent(s.MachineWin, s.CoinIn)]));
        }

        return new ReportData(rows);
    }
}
