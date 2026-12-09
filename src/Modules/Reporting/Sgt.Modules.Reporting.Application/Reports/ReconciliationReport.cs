using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using static Sgt.Modules.Reporting.Application.Reports.ReportFormat;

namespace Sgt.Modules.Reporting.Application.Reports;

/// <summary>
/// Sabah çapraz mutabakat fark listesi (karar 25). Çiftlerde fark = sol − sağ. Bir taraf yoksa "NoData" (aralığın tamamında yoksa tek satır).
/// Gün başına her alan için tek sözleşme sorgusu yapılır.
/// </summary>
public sealed class ReconciliationReport(IEnumerable<IReconciliationSource> sources) : IReportDefinition
{
    internal const string Match = "Match";
    internal const string Difference = "Difference";
    internal const string NoDataStatus = "NoData";

    private static readonly (ReconciliationArea Left, ReconciliationArea Right)[] Pairs =
    [
        (ReconciliationArea.Cage, ReconciliationArea.Drop),
        (ReconciliationArea.Cage, ReconciliationArea.Accounting),
        (ReconciliationArea.FoodBeverage, ReconciliationArea.Accounting),
        (ReconciliationArea.FoodBeverage, ReconciliationArea.Folio),
    ];

    private readonly Dictionary<ReconciliationArea, IReconciliationSource> _sources = sources.ToDictionary(s => s.Area);

    public string Code => "reconciliation";

    public string Permission => "report.reconciliation:view";

    public string Title => "Mutabakat fark listesi";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Gün"), new("pair", "Çift"), new("currency", "Para birimi"), new("left", "Sol", true), new("right", "Sağ", true),
        new("difference", "Fark", true), new("status", "Durum"),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var perPair = Pairs.ToDictionary(p => p, _ => new List<(DateOnly Day, IReadOnlyList<string>[] Rows, bool NoData)>());
        foreach (var day in range.Days())
        {
            var figures = new Dictionary<ReconciliationArea, IReadOnlyList<ReconciliationFigure>?>();
            foreach (var area in Pairs.SelectMany(p => new[] { p.Left, p.Right }).Distinct())
            {
                figures[area] = _sources.TryGetValue(area, out var source) ? await source.Figures(tenantId, day, ct) : null;
            }

            foreach (var pair in Pairs)
            {
                var (left, right) = (figures[pair.Left], figures[pair.Right]);
                perPair[pair].Add(left is null || right is null
                    ? (day.Date, [], true)
                    : (day.Date, Compare(day.Date, $"{pair.Left}-{pair.Right}", left, right), false));
            }
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var pair in Pairs)
        {
            var name = $"{pair.Left}-{pair.Right}";
            var days = perPair[pair];
            if (days.All(d => d.NoData))
            {
                rows.Add([$"{Day(range.From)}..{Day(range.To)}", name, string.Empty, string.Empty, string.Empty, string.Empty, NoDataStatus]);
                continue;
            }

            foreach (var d in days)
            {
                if (d.NoData)
                {
                    rows.Add([Day(d.Day), name, string.Empty, string.Empty, string.Empty, string.Empty, NoDataStatus]);
                }
                else
                {
                    rows.AddRange(d.Rows);
                }
            }
        }

        return new ReportData(rows);
    }

    private static IReadOnlyList<string>[] Compare(DateOnly day, string pair, IReadOnlyList<ReconciliationFigure> left, IReadOnlyList<ReconciliationFigure> right)
    {
        var l = left.GroupBy(f => f.Currency, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(f => f.Amount), StringComparer.Ordinal);
        var r = right.GroupBy(f => f.Currency, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(f => f.Amount), StringComparer.Ordinal);
        return l.Keys.Union(r.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(c =>
        {
            var (a, b) = (l.GetValueOrDefault(c), r.GetValueOrDefault(c));
            return (IReadOnlyList<string>)[Day(day), pair, c, Num(a), Num(b), Num(a - b), a == b ? Match : Difference];
        }).ToArray();
    }
}
