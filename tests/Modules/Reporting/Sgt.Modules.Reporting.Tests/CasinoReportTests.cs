using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Tests;

public sealed class CasinoReportTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly IClock Clock = new ClockAt(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));

    private static ReportRange Range(int days) => ReportRange.Create(Today.AddDays(1 - days), Today, Today).Value;

    private static DailyCageSummary Cage(decimal sales, decimal redemptions) =>
        new(1, 1, 0, [new CageCurrencyTotals("TRY", sales, redemptions, 5m, 6m, -2m)]);

    [Theory]
    [InlineData(null, null)]
    [InlineData("2026-12-05", "2026-12-06")] // gelecek
    [InlineData("2026-12-04", "2026-12-01")] // ters
    [InlineData("2026-08-01", "2026-12-04")] // 93 günden uzun
    public void KK2_range_is_required_and_bounded(string? from, string? to)
    {
        var result = ReportRange.Create(from is null ? null : DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), to is null ? null : DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture), Today);

        Assert.True(result.IsFailure);
        Assert.Equal(ReportingErrors.InvalidRange, result.Error);
    }

    [Fact]
    public void KK2_93_day_range_is_the_maximum()
    {
        Assert.True(ReportRange.Create(Today.AddDays(-92), Today, Today).IsSuccess);
        Assert.True(ReportRange.Create(Today.AddDays(-93), Today, Today).IsFailure);
    }

    [Fact]
    public async Task KK3_KK4_cage_report_asks_one_summary_per_day_and_computes_net()
    {
        var cage = new CageByDay(_ => Cage(100m, 30m));

        var data = await new CageReport(cage).Build(Tenant, Range(3), default);

        Assert.Equal(3, cage.Calls);
        Assert.Equal(3, data.Rows!.Count);
        Assert.Equal(["2026-12-02", "TRY", "100.00", "30.00", "70.00", "5.00", "6.00", "-2.00"], data.Rows[0]);
    }

    [Fact]
    public async Task KK4_drop_hold_uses_account_buy_ins_plus_markers_as_drop_and_leaves_hold_empty_when_drop_is_zero()
    {
        DailyCageSummary Day(decimal buyIn, decimal marker) =>
            new(1, 1, 0, [new CageCurrencyTotals("TRY", 999m, 0m, 0m, 0m, 0m)], [new CageFlowTotals("TRY", buyIn, 0m, 0m, marker, 0m, 0m, 0m)]);
        var cage = new CageByDay(d => d == Today ? Day(0m, 0m) : Day(150m, 50m));
        var floor = new FloorByDay(_ => new DailyFloorSummary(4, [new LiveCurrencyTotals("TRY", 50m, 30m)], []));

        var data = await new DropHoldReport(cage, floor).Build(Tenant, Range(2), default);

        Assert.Equal(["2026-12-03", "TRY", "200.00", "30.00", "15.00"], data.Rows![0]); // çip satışı (999) drop değildir
        Assert.Equal(["2026-12-04", "TRY", "0.00", "30.00", string.Empty], data.Rows[1]);
        Assert.Contains("buy-in", new DropHoldReport(cage, floor).Columns[2].Title, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KK5_table_performance_is_hourly_with_one_query_and_slot_hold_is_win_over_coin_in()
    {
        var hourly = new HourlyFake([
            new TableHourTotals(Today, 22, "BJ-2", "EUR", 3, 50m, 80m),
            new TableHourTotals(Today, 21, "BJ-2", "EUR", 1, 10m, -5m),
        ]);
        var floor = new FloorByDay(_ => new DailyFloorSummary(4, [], [new SlotCurrencyTotals("EUR", 1000m, 80m)]));

        var table = await new TablePerformanceReport(hourly).Build(Tenant, Range(3), default);
        var slot = await new SlotPerformanceReport(floor).Build(Tenant, Range(1), default);

        Assert.Equal(1, hourly.Calls);
        Assert.Equal(BusinessDay.For(Today.AddDays(-2)).Start, hourly.LastFrom);
        Assert.Equal(BusinessDay.For(Today).End, hourly.LastTo);
        Assert.Equal(["2026-12-04", "21:00", "BJ-2", "EUR", "1", "10.00", "-5.00", "-15.00"], table.Rows![0]); // saate göre sıralı
        Assert.Equal(["2026-12-04", "22:00", "BJ-2", "EUR", "3", "50.00", "80.00", "30.00"], table.Rows[1]);
        Assert.Equal(["2026-12-04", "EUR", "1000.00", "80.00", "8.00"], slot.Rows![0]);
    }

    private sealed class HourlyFake(IReadOnlyList<TableHourTotals> rows) : ITableHourlyQuery
    {
        public int Calls { get; private set; }

        public DateTimeOffset LastFrom { get; private set; }

        public DateTimeOffset LastTo { get; private set; }

        public Task<IReadOnlyList<TableHourTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            Calls++;
            (LastFrom, LastTo) = (from, to);
            return Task.FromResult(rows);
        }
    }

    [Fact]
    public async Task KK6_player_and_host_reports_return_no_data_without_a_source_and_contain_no_names()
    {
        var player = await new PlayerValueReport(new NullPlayers()).Build(Tenant, Range(1), default);
        Assert.Null(player.Rows);

        var withData = await new PlayerValueReport(new FixedPlayers()).Build(Tenant, Range(1), default);
        Assert.Equal(["P-2", "TRY", "10.00", "500.00", "-40.00", "5.00", "120"], withData.Rows![0]);
        Assert.DoesNotContain(new PlayerValueReport(new NullPlayers()).Columns, c => c.Key.Contains("name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task KK7_reconciliation_reports_match_difference_and_collapses_missing_pairs()
    {
        var sources = new IReconciliationSource[]
        {
            new FigureSource(ReconciliationArea.Cage, new ReconciliationFigure("TRY", 100m), new ReconciliationFigure("EUR", 10m)),
            new FigureSource(ReconciliationArea.Drop, new ReconciliationFigure("TRY", 100m), new ReconciliationFigure("EUR", 7m)),
        };

        var data = await new ReconciliationReport(sources).Build(Tenant, Range(2), default);

        Assert.Contains(data.Rows!, r => r[1] == "Cage-Drop" && r[2] == "TRY" && r[5] == "0.00" && r[6] == "Match");
        Assert.Contains(data.Rows!, r => r[1] == "Cage-Drop" && r[2] == "EUR" && r[5] == "3.00" && r[6] == "Difference");
        var missing = data.Rows!.Where(r => r[1] == "Cage-Accounting").ToList();
        Assert.Single(missing); // 2 gün de yok: tek satır
        Assert.Equal("NoData", missing[0][6]);
        Assert.Equal(2 * 2 + 3, data.Rows!.Count);
    }

    [Fact]
    public async Task KK3_handler_pages_rows_and_validates_page_and_range()
    {
        var catalog = new ReportCatalog([new CageReport(new CageByDay(_ => Cage(1m, 0m)))]);
        var handler = new RunReportHandler(new ReportRunner(catalog, Clock));

        var page = await handler.Handle(new RunReportQuery(Tenant, "cage", Today.AddDays(-4), Today, 2, 2), default);
        Assert.Equal(5, page.Value.TotalRows);
        Assert.Equal(2, page.Value.Rows.Count);
        Assert.Equal("2026-12-02", page.Value.Rows[0][0]);

        Assert.Equal(ReportingErrors.InvalidPage, (await handler.Handle(new RunReportQuery(Tenant, "cage", Today, Today, 0, 10), default)).Error);
        Assert.Equal(ReportingErrors.InvalidPage, (await handler.Handle(new RunReportQuery(Tenant, "cage", Today, Today, 1, 501), default)).Error);
        Assert.Equal(ReportingErrors.InvalidRange, (await handler.Handle(new RunReportQuery(Tenant, "cage", null, Today, 1, 10), default)).Error);
        Assert.Equal(ReportingErrors.ReportNotFound, (await handler.Handle(new RunReportQuery(Tenant, "nope", Today, Today, 1, 10), default)).Error);
    }

    private sealed class NullPlayers : IPlayerValueSource
    {
        public Task<IReadOnlyList<PlayerValueRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult<IReadOnlyList<PlayerValueRow>?>(null);
    }

    private sealed class FixedPlayers : IPlayerValueSource
    {
        public Task<IReadOnlyList<PlayerValueRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PlayerValueRow>?>([new PlayerValueRow("P-2", "TRY", 10m, 500m, -40m, 5m, 120), new PlayerValueRow("P-9", "TRY", 1m, 1m, 1m, 1m, 1)]);
    }
}
