using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Ports;

namespace Sgt.Modules.Reporting.Tests;

public sealed class LiveFloorTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    // KKTC 4 Aralık 2026 12:00 yerel = 10:00 UTC (EET); gün başından 12 saat.
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task KK1_KK2_KK3_tables_occupancy_figures_hourly_estimates_and_cage()
    {
        var clock = new MutableClock(Noon);
        var floor = new FakeFloor(new LiveFloorSnapshot(
            [new LiveTableState("BJ2", "TRY", 7, 2, 5000m, 1200m), new LiveTableState("BJ1", "TRY", 7, 5, 9000m, 4000m)], 40, 25, 10, 5));
        var handler = Handler(floor, clock, new DailyFloorSummary(3, [new LiveCurrencyTotals("TRY", 1000m, 6000m)], [new SlotCurrencyTotals("TRY", 90000m, 600m)]),
            new DailyCageSummary(2, 1, 0, [new CageCurrencyTotals("TRY", 24000m, 0, 0, 0, -50m)], null, 2));

        var view = await handler.Handle(new GetLiveFloorQuery(Tenant), default);

        Assert.True(view.FloorAvailable);
        Assert.Equal(2, view.Tables.OpenTables);
        Assert.Equal(14, view.Tables.Seats);
        Assert.Equal(7, view.Tables.SeatedPlayers);
        Assert.Equal(50m, view.Tables.OccupancyPercent);
        Assert.Equal(["BJ1", "BJ2"], view.TablePage.Items.Select(t => t.TableCode));
        Assert.Equal(new LiveSlotStatus(40, 25, 10, 5), view.Slots);
        var f = Assert.Single(view.Figures);
        Assert.Equal(6600m, f.ProfitLoss);
        Assert.Equal(550m, f.HourlyWinEstimate);   // 6600 / 12
        Assert.Equal(2000m, f.HourlyDropEstimate); // 24000 / 12
        Assert.Equal(2, view.Cage.ShiftsOpen);
        Assert.Equal(2, view.Cage.RetryableHandResults);
        Assert.Equal(-50m, Assert.Single(view.Cage.Currencies).ClosingVariance);
    }

    [Fact]
    public async Task KK1_tables_are_paged()
    {
        var tables = Enumerable.Range(1, 5).Select(i => new LiveTableState($"T{i}", "TRY", 7, 1, 0m, 0m)).ToList();
        var handler = Handler(new FakeFloor(new LiveFloorSnapshot(tables, 0, 0, 0, 0)), new MutableClock(Noon));

        var page2 = (await handler.Handle(new GetLiveFloorQuery(Tenant, 2, 2), default)).TablePage;

        Assert.Equal(5, page2.Total);
        Assert.Equal(["T3", "T4"], page2.Items.Select(t => t.TableCode));
    }

    [Fact]
    public async Task KK4_without_floor_source_floor_is_unavailable_but_totals_still_fill()
    {
        var handler = Handler(new FakeFloor(null), new MutableClock(Noon), new DailyFloorSummary(0, [new LiveCurrencyTotals("EUR", 0m, 100m)], []));

        var view = await handler.Handle(new GetLiveFloorQuery(Tenant), default);

        Assert.False(view.FloorAvailable);
        Assert.Equal(0, view.Tables.OpenTables);
        Assert.Equal(100m, Assert.Single(view.Figures).ProfitLoss);
    }

    [Fact]
    public async Task KK2_hourly_estimate_uses_at_least_one_hour()
    {
        var handler = Handler(new FakeFloor(null), new MutableClock(new DateTimeOffset(2026, 12, 3, 22, 10, 0, TimeSpan.Zero)), // KKTC 00:10
            new DailyFloorSummary(0, [new LiveCurrencyTotals("TRY", 0m, 300m)], []));

        var f = Assert.Single((await handler.Handle(new GetLiveFloorQuery(Tenant), default)).Figures);

        Assert.Equal(300m, f.HourlyWinEstimate);
    }

    [Fact]
    public async Task KK5_is_cached_within_ttl_and_marks_update_time()
    {
        var clock = new MutableClock(Noon);
        var floor = new FakeFloor(null);
        var handler = Handler(floor, clock);

        await handler.Handle(new GetLiveFloorQuery(Tenant), default);
        clock.Now = Noon.AddSeconds(5);
        var second = await handler.Handle(new GetLiveFloorQuery(Tenant), default);
        clock.Now = Noon.AddSeconds(11);
        var third = await handler.Handle(new GetLiveFloorQuery(Tenant), default);

        Assert.Equal(2, floor.Calls);
        Assert.Equal(Noon, second.UpdatedAt);
        Assert.Equal(5, second.AgeSeconds);
        Assert.False(second.IsStale);
        Assert.Equal(Noon.AddSeconds(11), third.UpdatedAt);
    }

    [Fact]
    public async Task KK5_cache_is_tenant_scoped()
    {
        var floor = new FakeFloor(null);
        var handler = Handler(floor, new MutableClock(Noon));

        await handler.Handle(new GetLiveFloorQuery(Tenant), default);
        await handler.Handle(new GetLiveFloorQuery(new TenantId(Guid.NewGuid())), default);

        Assert.Equal(2, floor.Calls);
    }

    [Fact]
    public async Task KK5_source_failure_returns_last_good_data_marked_stale()
    {
        var clock = new MutableClock(Noon);
        var floor = new FakeFloor(new LiveFloorSnapshot([new LiveTableState("BJ1", "TRY", 7, 1, 0m, 0m)], 0, 0, 0, 0));
        var handler = Handler(floor, clock);
        await handler.Handle(new GetLiveFloorQuery(Tenant), default);

        floor.Fail = true;
        clock.Now = Noon.AddSeconds(20);
        var view = await handler.Handle(new GetLiveFloorQuery(Tenant), default);

        Assert.True(view.IsStale);
        Assert.Equal(Noon, view.UpdatedAt);
        Assert.Equal(1, view.Tables.OpenTables);
    }

    [Fact]
    public async Task KK5_source_failure_without_previous_data_throws()
    {
        var floor = new FakeFloor(null) { Fail = true };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(floor, new MutableClock(Noon)).Handle(new GetLiveFloorQuery(Tenant), default));
    }

    [Fact]
    public async Task KK5_data_older_than_sixty_seconds_is_stale_even_without_failure()
    {
        var clock = new MutableClock(Noon);
        var cache = new ReportCache(clock);
        var handler = Handler(new FakeFloor(null), clock, cache: cache);
        await handler.Handle(new GetLiveFloorQuery(Tenant), default);

        clock.Now = Noon.AddSeconds(5);
        Assert.False((await handler.Handle(new GetLiveFloorQuery(Tenant), default)).IsStale);
        clock.Now = Noon.AddSeconds(70); // kaynak tekrar çağrılır ve yeni sonuç döner
        Assert.False((await handler.Handle(new GetLiveFloorQuery(Tenant), default)).IsStale);
    }

    private static GetLiveFloorHandler Handler(
        FakeFloor floor, MutableClock clock, DailyFloorSummary? daily = null, DailyCageSummary? cage = null, ReportCache? cache = null) =>
        new(floor, new FixedFloor(daily ?? new DailyFloorSummary(0, [], [])), new FixedCage(cage ?? new DailyCageSummary(0, 0, 0, [])), cache ?? new ReportCache(clock), clock);
}

internal sealed class MutableClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset Now { get; set; } = now;

    public DateTimeOffset UtcNow => Now;
}

internal sealed class FakeFloor(LiveFloorSnapshot? snapshot) : ILiveFloorSource
{
    public int Calls { get; private set; }

    public bool Fail { get; set; }

    public Task<LiveFloorSnapshot?> Snapshot(TenantId tenantId, CancellationToken ct)
    {
        Calls++;
        return Fail ? throw new InvalidOperationException("kaynak yok") : Task.FromResult(snapshot);
    }
}

internal sealed class FixedFloor(DailyFloorSummary summary) : IDailyFloorQuery
{
    public Task<DailyFloorSummary> For(TenantId tenantId, BusinessDay day, CancellationToken ct) => Task.FromResult(summary);
}

internal sealed class FixedCage(DailyCageSummary summary) : IDailyCageQuery
{
    public Task<DailyCageSummary> For(TenantId tenantId, BusinessDay day, CancellationToken ct) => Task.FromResult(summary);
}
