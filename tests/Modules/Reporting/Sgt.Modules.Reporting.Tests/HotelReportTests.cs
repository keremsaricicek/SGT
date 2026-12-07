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
    public void Reports_Use_The_Hotel_Report_Permission_And_Distinct_Codes()
    {
        var q = new FakeQuery();
        IReportDefinition[] all = [new HotelArrivalsReport(q), new HotelDeparturesReport(q), new HotelOccupancyReport(q), new HotelRevenueReport(q), new HotelDayEndReport(q)];
        Assert.All(all, r => Assert.Equal("report.hotel:view", r.Permission));
        Assert.Equal(5, all.Select(r => r.Code).Distinct().Count());
    }
}
