using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Modules.Reporting.Tests;

public sealed class OperationsReportTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly ReportRange Range = ReportRange.Create(Today.AddDays(-6), Today, Today).Value;

    [Fact]
    public async Task KK1_fnb_report_sorts_rows_and_formats_amounts()
    {
        var report = new FbReport(new Fb([new FbReportRow("Raki", "TRY", 3, 450m, 0m, 120m), new FbReportRow("Kahve", "TRY", 10, 300.5m, 30m, 40m)]));

        var data = await report.Build(Tenant, Range, default);

        Assert.Equal(["Kahve", "TRY", "10.00", "300.50", "30.00", "40.00"], data.Rows![0]);
        Assert.Equal(report.Columns.Count, data.Rows[0].Count);
    }

    [Fact]
    public async Task KK2_accounting_summary_lists_sections_in_order()
    {
        var report = new AccountingSummaryReport(new Acc([new AccountingReportRow("Mizan", "100 Kasa", "TRY", 10m, 4m, 6m), new AccountingReportRow("Gelir", "600", "TRY", 0m, 9m, -9m)]));

        var data = await report.Build(Tenant, Range, default);

        Assert.Equal(["Gelir", "600", "TRY", "0.00", "9.00", "-9.00"], data.Rows![0]);
        Assert.Equal(report.Columns.Count, data.Rows[1].Count);
    }

    [Fact]
    public async Task KK3_hr_report_has_only_department_totals()
    {
        var report = new HrSummaryReport(new Hr([new HrReportRow("Kasa", 4, 80, 12.5m, "TRY", 90000m)]));

        var data = await report.Build(Tenant, Range, default);

        Assert.Equal(["Kasa", "4", "80", "12.50", "TRY", "90000.00"], data.Rows![0]);
        Assert.DoesNotContain(report.Columns, c => c.Key is "name" or "employee" or "nationalId");
    }

    [Fact]
    public async Task KK4_without_a_source_reports_have_no_data_but_keep_their_columns()
    {
        var table = await new ReportRunner(
            new ReportCatalog([new FbReport(new Fb(null)), new AccountingSummaryReport(new Acc(null)), new HrSummaryReport(new Hr(null))]),
            new ClockAt(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero)))
            .Build(Tenant, "hr", Today, Today, default);

        Assert.False(table.Value.HasData);
        Assert.Empty(table.Value.Rows);
        Assert.NotEmpty(table.Value.Columns);
    }

    [Fact]
    public void KK5_every_report_permission_is_a_screen_view_code_and_codes_are_unique()
    {
        var definitions = new IReportDefinition[]
        {
            new FbReport(new Fb(null)), new AccountingSummaryReport(new Acc(null)), new HrSummaryReport(new Hr(null)),
        };

        Assert.All(definitions, d => Assert.EndsWith(":view", d.Permission, StringComparison.Ordinal));
        Assert.Equal(definitions.Length, definitions.Select(d => d.Code).Distinct().Count());
    }

    private sealed class Fb(IReadOnlyList<FbReportRow>? rows) : IFbReportSource
    {
        public Task<IReadOnlyList<FbReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult(rows);
    }

    private sealed class Acc(IReadOnlyList<AccountingReportRow>? rows) : IAccountingReportSource
    {
        public Task<IReadOnlyList<AccountingReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult(rows);
    }

    private sealed class Hr(IReadOnlyList<HrReportRow>? rows) : IHrReportSource
    {
        public Task<IReadOnlyList<HrReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult(rows);
    }
}
