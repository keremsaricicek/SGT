using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Modules.Reporting.Tests;

public sealed class HotelReportTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly ReportRange Range = ReportRange.Create(Today.AddDays(-1), Today, Today).Value;

    private sealed class FakeQuery : IHotelReportQuery
    {
        public Task<IReadOnlyList<HotelMovementRow>> Arrivals(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HotelMovementRow>>([new(Today, "ab12cd34", "STD", "101", "CheckedIn", 2, 2, "Direct")]);

        public Task<IReadOnlyList<HotelMovementRow>> Departures(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HotelMovementRow>>([]);

        public Task<IReadOnlyList<HotelOccupancyRow>> Occupancy(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HotelOccupancyRow>>([new(Today, 8, 2), new(Today.AddDays(-1), 0, 0)]);

        public Task<IReadOnlyList<HotelRevenueRow>> Revenue(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HotelRevenueRow>>([new(Today, "RoomCharge", "EUR", 110m, 10m)]);

        public Task<IReadOnlyList<HotelPickupRow>> Pickup(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HotelPickupRow>>([new(Today, "EUR", 2, 5, 600m), new(Today, "TRY", 1, 0, 100m)]);

        public Task<IReadOnlyList<HotelDayEndRow>> DayEnds(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<HotelDayEndRow>>([new(Today, 3, 3, 1, new DateTimeOffset(2026, 12, 4, 23, 0, 0, TimeSpan.Zero))]);
    }

    [Fact]
    public async Task Reports_Map_Contract_Rows_To_Columns_With_Percent_And_Net()
    {
        var q = new FakeQuery();
        var arrivals = await new HotelArrivalsReport(q).Build(Tenant, Range, default);
        Assert.Equal("ab12cd34", arrivals.Rows![0][1]);
        Assert.Equal("101", arrivals.Rows[0][3]);
        Assert.Equal(new HotelArrivalsReport(q).Columns.Count, arrivals.Rows[0].Count);

        var occ = (await new HotelOccupancyReport(q).Build(Tenant, Range, default)).Rows!;
        Assert.Equal(new HotelOccupancyReport(q).Columns.Count, occ[0].Count);
        Assert.Equal(2, occ.Count);

        var revenue = (await new HotelRevenueReport(q).Build(Tenant, Range, default)).Rows!;
        Assert.Contains("RoomCharge", revenue[0]);
        Assert.Equal(new HotelRevenueReport(q).Columns.Count, revenue[0].Count);
        Assert.Single((await new HotelDayEndReport(q).Build(Tenant, Range, default)).Rows!);
    }

    [Fact]
    public async Task Revenue_Management_Computes_Adr_RevPar_With_Safe_Division_And_Away_From_Zero_Rounding()
    {
        var rows = (await new HotelRevenueManagementReport(new FakeQuery()).Build(Tenant, Range, default)).Rows!;
        // Today: 8 satılabilir, 2 dolu, net oda geliri 100 → doluluk 25.00, ADR 50.00, RevPAR 12.50
        var today = Assert.Single(rows, r => r[0] == "2026-12-04");
        Assert.Equal(["2026-12-04", "EUR", "8", "2", "25.00", "100.00", "50.00", "12.50"], today);
        // Dün: oda yok → bölme boş
        var yesterday = Assert.Single(rows, r => r[0] == "2026-12-03");
        Assert.Equal(["2026-12-03", "EUR", "0", "0", string.Empty, "0.00", string.Empty, string.Empty], yesterday);
        Assert.Equal(8, new HotelRevenueManagementReport(new FakeQuery()).Columns.Count);
        Assert.Equal("0.01", HotelRevenueManagementReport.Ratio(0.005m, 1m));
    }

    [Fact]
    public async Task Pickup_Maps_Rows_And_Guards_Zero_Nights()
    {
        var rows = (await new HotelPickupReport(new FakeQuery()).Build(Tenant, Range, default)).Rows!;
        Assert.Equal(["2026-12-04", "EUR", "2", "5", "600.00", "120.00"], rows[0]);
        Assert.Equal(string.Empty, rows[1][5]);
        Assert.Equal(new HotelPickupReport(new FakeQuery()).Columns.Count, rows[0].Count);
    }

    [Fact]
    public void Reports_Use_The_Hotel_Report_Permission_And_Distinct_Codes()
    {
        var q = new FakeQuery();
        IReportDefinition[] all = [new HotelArrivalsReport(q), new HotelDeparturesReport(q), new HotelOccupancyReport(q), new HotelRevenueReport(q), new HotelDayEndReport(q), new HotelRevenueManagementReport(q), new HotelPickupReport(q)];
        Assert.All(all, r => Assert.Equal("report.hotel:view", r.Permission));
        Assert.Equal(7, all.Select(r => r.Code).Distinct().Count());
    }
}
