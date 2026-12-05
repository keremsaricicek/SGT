using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.Identity.Contracts;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Modules.Reporting.Infrastructure;

/// <summary>
/// Kaynak adaptörleri: diğer modüllerin Contracts'taki salt-okuma sorgularını rapor satırlarına birleştirir (Spec 045-046).
/// Her adaptör aralık başına sabit sayıda sözleşme sorgusu yapar (satır/gün başına sorgu yok); tenant kapsamı sözleşme sorgularındadır.
/// Bağlı olmayan alanlar "veri yok" (null) kalır.
/// </summary>
internal sealed class PlayerValueSource(IPlayerPlayQuery play, IPlayerLoyaltyReportQuery loyalty, IPlayerReportQuery players) : IPlayerValueSource
{
    internal const string NoCurrency = "-";
    internal const string UnknownPlayer = "(bilinmiyor)";

    public async Task<IReadOnlyList<PlayerValueRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var plays = await play.ForRange(tenantId, range.FromInstant, range.ToInstant, ct);
        var comps = await loyalty.Comps(tenantId, range.FromInstant, range.ToInstant, ct);
        var points = (await loyalty.Points(tenantId, range.FromInstant, range.ToInstant, ct)).GroupBy(p => p.PlayerId).ToDictionary(g => g.Key, g => g.Sum(p => p.PointsEarned));

        var ids = plays.Select(p => p.PlayerId).Concat(comps.Select(c => c.PlayerId)).Concat(points.Keys).Distinct().ToList();
        var numbers = await players.PlayerNumbers(tenantId, ids, ct);
        var playByKey = plays.ToDictionary(p => (p.PlayerId, p.Currency));
        var compByKey = comps.GroupBy(c => (c.PlayerId, c.Currency)).ToDictionary(g => g.Key, g => g.Sum(c => c.Amount));

        var rows = new List<PlayerValueRow>();
        foreach (var player in ids)
        {
            var currencies = playByKey.Keys.Where(k => k.PlayerId == player).Select(k => k.Currency)
                .Concat(compByKey.Keys.Where(k => k.PlayerId == player).Select(k => k.Currency))
                .Distinct().Order(StringComparer.Ordinal).ToList();
            if (currencies.Count == 0)
            {
                currencies.Add(NoCurrency); // yalnız puanı olan oyuncu
            }

            var number = numbers.GetValueOrDefault(player) ?? UnknownPlayer;
            for (var i = 0; i < currencies.Count; i++)
            {
                var currency = currencies[i];
                var p = playByKey.GetValueOrDefault((player, currency));
                var adt = p is { DaysPlayed: > 0 } ? p.TheoreticalWin / p.DaysPlayed : 0m;
                // Puan para biriminden bağımsızdır: çift sayılmasın diye oyuncunun ilk satırına yazılır.
                rows.Add(new PlayerValueRow(
                    number, currency, adt, p?.TotalWager ?? 0m, p?.PlayerResult ?? 0m, compByKey.GetValueOrDefault((player, currency)),
                    i == 0 ? points.GetValueOrDefault(player) : 0));
            }
        }

        return rows;
    }
}

internal sealed class HostActivitySource(
    IPlayerReportQuery players, IPlayerPlayQuery play, IPlayerLoyaltyReportQuery loyalty, IPlayerAccountReportQuery accounts, IUserNameQuery names) : IHostActivitySource
{
    public async Task<IReadOnlyList<HostActivityRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var assignments = await players.HostAssignments(tenantId, ct);
        if (assignments.Count == 0)
        {
            return [];
        }

        var hostOf = assignments.ToDictionary(a => a.PlayerId, a => a.HostUserId);
        var plays = (await play.ForRange(tenantId, range.FromInstant, range.ToInstant, ct)).Where(p => hostOf.ContainsKey(p.PlayerId)).ToList();
        var comps = (await loyalty.Comps(tenantId, range.FromInstant, range.ToInstant, ct)).Where(c => hostOf.ContainsKey(c.PlayerId)).ToList();
        var money = (await accounts.ForRange(tenantId, range.FromInstant, range.ToInstant, ct)).Where(a => hostOf.ContainsKey(a.PlayerId)).ToList();
        var hostNames = await names.DisplayNames(tenantId, assignments.Select(a => a.HostUserId).Distinct().ToList(), ct);

        var rows = new List<HostActivityRow>();
        foreach (var host in assignments.GroupBy(a => a.HostUserId))
        {
            var name = hostNames.GetValueOrDefault(host.Key) ?? PlayerValueSource.UnknownPlayer;
            var ofHost = hostOf.Where(kv => kv.Value == host.Key).Select(kv => kv.Key).ToHashSet();
            var currencies = plays.Where(p => ofHost.Contains(p.PlayerId)).Select(p => p.Currency)
                .Concat(comps.Where(c => ofHost.Contains(c.PlayerId)).Select(c => c.Currency))
                .Concat(money.Where(m => ofHost.Contains(m.PlayerId)).Select(m => m.Currency))
                .Distinct().Order(StringComparer.Ordinal).ToList();
            if (currencies.Count == 0)
            {
                rows.Add(new HostActivityRow(name, PlayerValueSource.NoCurrency, ofHost.Count, 0, 0m, 0m, 0m));
                continue;
            }

            rows.AddRange(currencies.Select(currency => new HostActivityRow(
                name, currency, ofHost.Count,
                plays.Where(p => ofHost.Contains(p.PlayerId) && p.Currency == currency).Sum(p => p.DaysPlayed),
                plays.Where(p => ofHost.Contains(p.PlayerId) && p.Currency == currency).Sum(p => p.TheoreticalWin),
                comps.Where(c => ofHost.Contains(c.PlayerId) && c.Currency == currency).Sum(c => c.Amount),
                money.Where(m => ofHost.Contains(m.PlayerId) && m.Currency == currency).Sum(m => m.MarkerRepayments))));
        }

        return rows;
    }
}

internal sealed class UnavailableReconciliationSource(ReconciliationArea area) : IReconciliationSource
{
    public ReconciliationArea Area => area;

    public Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReconciliationFigure>?>(null);
}

/// <summary>Kasa tarafı: Finance Contracts günlük özetinden net çip akışı (satış − bozdurma).</summary>
internal sealed class CageReconciliationSource(IDailyCageQuery cage) : IReconciliationSource
{
    public ReconciliationArea Area => ReconciliationArea.Cage;

    public async Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct) =>
        (await cage.For(tenantId, day, ct)).Currencies.Select(c => new ReconciliationFigure(c.Currency, c.ChipSales - c.ChipRedemptions)).ToList();
}

/// <summary>
/// Drop tarafı: oyuncu hesabı buy-in toplamı (nakit buy-in + marker verilen), Finance günlük özetinin akışlarından.
/// TANIM SAHİBE SORULDU: Contracts'ta ayrı drop sayımı yoktur (docs/denetim/2026-12-04-rapor-kaynaklari.md).
/// </summary>
internal sealed class DropReconciliationSource(IDailyCageQuery cage) : IReconciliationSource
{
    public ReconciliationArea Area => ReconciliationArea.Drop;

    public async Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct) =>
        (await cage.For(tenantId, day, ct)).Flows?.Select(f => new ReconciliationFigure(f.Currency, f.AccountBuyIns + f.MarkersIssued)).ToList();
}

internal sealed class FbReportSource(IFbReportQuery query) : IFbReportSource
{
    public async Task<IReadOnlyList<FbReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var sales = await query.Sales(tenantId, range.FromInstant, range.ToInstant, ct);
        var comps = await query.Comps(tenantId, range.FromInstant, range.ToInstant, ct);
        var stock = await query.StockAt(tenantId, range.ToInstant, ct);
        return sales.Select(s => new FbReportRow(s.Product, s.Currency, s.Quantity, s.SalesAmount, 0m, 0m))
            .Concat(comps.Select(c => new FbReportRow("[Comp ödemeleri]", c.Currency, 0m, 0m, c.Amount, 0m)))
            .Concat(stock.Select(i => new FbReportRow($"[Stok] {i.Item} ({i.Unit})", PlayerValueSource.NoCurrency, 0m, 0m, 0m, i.Balance)))
            .ToList();
    }
}

internal sealed class AccountingReportSource(IAccountingSummaryQuery query) : IAccountingReportSource
{
    public async Task<IReadOnlyList<AccountingReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        return (await query.Summary(tenantId, range.From, range.To, ct))
            .Select(l => new AccountingReportRow(Section(l.Section), $"{l.AccountCode} {l.AccountName}", l.Currency, l.Debit, l.Credit, l.Balance))
            .ToList();
    }

    private static string Section(string section) => section switch
    {
        "TrialBalance" => "Mizan",
        "Income" => "Gelir",
        "Expense" => "Gider",
        _ => section,
    };
}

internal sealed class HrReportSource(IHrReportQuery query) : IHrReportSource
{
    public async Task<IReadOnlyList<HrReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        return (await query.ForRange(tenantId, range.From, range.To, ct))
            .Select(h => new HrReportRow(h.Department, h.Headcount, h.AttendanceDays, decimal.Round(h.OvertimeMinutes / 60m, 2), h.Currency, h.PayrollNet))
            .ToList();
    }
}
