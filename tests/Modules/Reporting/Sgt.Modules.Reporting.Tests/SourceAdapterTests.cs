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
using Sgt.Modules.Reporting.Infrastructure;

namespace Sgt.Modules.Reporting.Tests;

/// <summary>Rapor kaynak adaptörleri: sözleşme sorgularını doğru birleştirir, aralık başına sabit sayıda sorgu yapar.</summary>
public sealed class SourceAdapterTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly ReportRange Range = ReportRange.Create(Today.AddDays(-2), Today, Today).Value;
    private static readonly Guid P1 = Guid.NewGuid();
    private static readonly Guid P2 = Guid.NewGuid();
    private static readonly Guid Host = Guid.NewGuid();

    [Fact]
    public async Task Player_value_joins_play_comp_points_and_numbers_with_adt_and_single_points_row()
    {
        var play = new Play([new PlayerPlayTotals(P1, "EUR", 2, 100m, 5000m, -300m), new PlayerPlayTotals(P1, "TRY", 1, 10m, 400m, 20m)]);
        var loyalty = new Loyalty([new PlayerCompRangeTotal(P1, "EUR", 25m), new PlayerCompRangeTotal(P2, "TRY", 7m)], [new PlayerPointsRangeTotal(P1, 120), new PlayerPointsRangeTotal(P2, 9)]);
        var players = new Players([], new Dictionary<Guid, string> { [P1] = "P-1", [P2] = "P-2" });

        var rows = (await new PlayerValueSource(play, loyalty, players).Rows(Tenant, Range, default))!;

        Assert.Equal(3, rows.Count);
        var eur = rows.Single(r => r.PlayerNumber == "P-1" && r.Currency == "EUR");
        Assert.Equal((50m, 5000m, -300m, 25m, 120L), (eur.AverageDailyTheo, eur.TotalWager, eur.WinLoss, eur.CompGiven, eur.LoyaltyPoints)); // ADT = 100 / 2 gün
        Assert.Equal(0, rows.Single(r => r.PlayerNumber == "P-1" && r.Currency == "TRY").LoyaltyPoints); // puan çift sayılmaz
        Assert.Equal((7m, 9L), (rows.Single(r => r.PlayerNumber == "P-2").CompGiven, rows.Single(r => r.PlayerNumber == "P-2").LoyaltyPoints));
        Assert.Equal(1, play.Calls);
        Assert.Equal(1, players.NumberCalls);
        Assert.Equal(Range.FromInstant, play.From);
        Assert.Equal(Range.ToInstant, play.To);
    }

    [Fact]
    public async Task Host_report_sums_portfolio_visits_comp_and_collections_and_keeps_idle_hosts()
    {
        var idleHost = Guid.NewGuid();
        var players = new Players([new HostAssignmentDto(Host, P1), new HostAssignmentDto(Host, P2), new HostAssignmentDto(idleHost, Guid.NewGuid())], new Dictionary<Guid, string>());
        var play = new Play([new PlayerPlayTotals(P1, "TRY", 2, 30m, 0m, 0m), new PlayerPlayTotals(P2, "TRY", 1, 5m, 0m, 0m), new PlayerPlayTotals(Guid.NewGuid(), "TRY", 9, 999m, 0m, 0m)]);
        var loyalty = new Loyalty([new PlayerCompRangeTotal(P2, "TRY", 11m)], []);
        var accounts = new Accounts([new PlayerAccountTotals(P1, "TRY", 0m, 0m, 70m, 0m)]);
        var names = new Names(new Dictionary<Guid, string> { [Host] = "Ayşe H." });

        var rows = (await new HostActivitySource(players, play, loyalty, accounts, names).Rows(Tenant, Range, default))!;

        var row = rows.Single(r => r.HostName == "Ayşe H.");
        Assert.Equal(("TRY", 2, 3, 35m, 11m, 70m), (row.Currency, row.Players, row.Visits, row.TheoreticalWin, row.CompGiven, row.Collections));
        var idle = rows.Single(r => r.HostName == "(bilinmiyor)");
        Assert.Equal(("-", 1, 0), (idle.Currency, idle.Players, idle.Visits));
        Assert.Equal(1, names.Calls);
    }

    [Fact]
    public async Task Drop_source_is_account_buy_ins_plus_markers_and_no_data_without_flows()
    {
        var withFlows = new CageByDay(_ => new DailyCageSummary(0, 0, 0, [], [new CageFlowTotals("TRY", 100m, 0m, 0m, 40m, 0m, 0m, 0m)]));
        var figures = await new DropReconciliationSource(withFlows).Figures(Tenant, BusinessDay.For(Today), default);

        Assert.Equal(new ReconciliationFigure("TRY", 140m), figures!.Single());
        Assert.Equal(ReconciliationArea.Drop, new DropReconciliationSource(withFlows).Area);
        Assert.Null(await new DropReconciliationSource(new CageByDay(_ => new DailyCageSummary(0, 0, 0, []))).Figures(Tenant, BusinessDay.For(Today), default));
    }

    [Fact]
    public async Task Fb_source_combines_sales_comp_and_period_end_stock()
    {
        var fb = new Fb();

        var rows = (await new FbReportSource(fb).Rows(Tenant, Range, default))!;

        Assert.Contains(rows, r => r.Product == "Kahve" && r.Quantity == 10m && r.SalesAmount == 300m);
        Assert.Contains(rows, r => r.Product == "[Comp ödemeleri]" && r.CompAmount == 50m);
        Assert.Contains(rows, r => r.Product == "[Stok] Süt (lt)" && r.StockQuantity == 12.5m);
        Assert.Equal(Range.ToInstant, fb.StockAtInstant);
    }

    [Fact]
    public async Task Accounting_and_hr_sources_map_sections_and_minutes()
    {
        var acc = new AccountingSummaryFake([new AccountingSummaryLine("TrialBalance", "100", "Kasa", "TRY", 10m, 4m, 6m), new AccountingSummaryLine("Income", "600", "Satış", "TRY", 0m, 9m, 9m)]);
        var accRows = (await new AccountingReportSource(acc).Rows(Tenant, Range, default))!;
        Assert.Equal(["Mizan", "Gelir"], accRows.Select(r => r.Section));
        Assert.Equal("100 Kasa", accRows[0].Item);
        Assert.Equal((Range.From, Range.To), (acc.From, acc.To));

        var hr = (await new HrReportSource(new HrFake([new HrDepartmentTotals("Kasa", 4, 80, 750, "TRY", 90000m)])).Rows(Tenant, Range, default))!;
        Assert.Equal(12.5m, hr.Single().OvertimeHours);
    }

    private sealed class Play(IReadOnlyList<PlayerPlayTotals> rows) : IPlayerPlayQuery
    {
        public int Calls { get; private set; }

        public DateTimeOffset From { get; private set; }

        public DateTimeOffset To { get; private set; }

        public Task<IReadOnlyList<PlayerPlayTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            Calls++;
            (From, To) = (from, to);
            return Task.FromResult(rows);
        }
    }

    private sealed class Loyalty(IReadOnlyList<PlayerCompRangeTotal> comps, IReadOnlyList<PlayerPointsRangeTotal> points) : IPlayerLoyaltyReportQuery
    {
        public Task<IReadOnlyList<PlayerCompRangeTotal>> Comps(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult(comps);

        public Task<IReadOnlyList<PlayerPointsRangeTotal>> Points(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult(points);
    }

    private sealed class Players(IReadOnlyList<HostAssignmentDto> assignments, IReadOnlyDictionary<Guid, string> numbers) : IPlayerReportQuery
    {
        public int NumberCalls { get; private set; }

        public Task<IReadOnlyList<HostAssignmentDto>> HostAssignments(TenantId tenantId, CancellationToken ct) => Task.FromResult(assignments);

        public Task<IReadOnlyDictionary<Guid, string>> PlayerNumbers(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
        {
            NumberCalls++;
            return Task.FromResult(numbers);
        }
    }

    private sealed class Accounts(IReadOnlyList<PlayerAccountTotals> rows) : IPlayerAccountReportQuery
    {
        public Task<IReadOnlyList<PlayerAccountTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult(rows);
    }

    private sealed class Names(IReadOnlyDictionary<Guid, string> names) : IUserNameQuery
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyDictionary<Guid, string>> DisplayNames(TenantId tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(names);
        }
    }

    private sealed class Fb : IFbReportQuery
    {
        public DateTimeOffset StockAtInstant { get; private set; }

        public Task<IReadOnlyList<FbProductSales>> Sales(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FbProductSales>>([new FbProductSales("Kahve", "TRY", 10m, 300m)]);

        public Task<IReadOnlyList<FbCompTotal>> Comps(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FbCompTotal>>([new FbCompTotal("TRY", 50m)]);

        public Task<IReadOnlyList<FbStockBalance>> StockAt(TenantId tenantId, DateTimeOffset at, CancellationToken ct)
        {
            StockAtInstant = at;
            return Task.FromResult<IReadOnlyList<FbStockBalance>>([new FbStockBalance("Süt", "lt", 12.5m)]);
        }
    }

    private sealed class AccountingSummaryFake(IReadOnlyList<AccountingSummaryLine> lines) : IAccountingSummaryQuery
    {
        public DateOnly From { get; private set; }

        public DateOnly To { get; private set; }

        public Task<IReadOnlyList<AccountingSummaryLine>> Summary(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
        {
            (From, To) = (from, to);
            return Task.FromResult(lines);
        }
    }

    private sealed class HrFake(IReadOnlyList<HrDepartmentTotals> rows) : IHrReportQuery
    {
        public Task<IReadOnlyList<HrDepartmentTotals>> ForRange(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) => Task.FromResult(rows);
    }
}
