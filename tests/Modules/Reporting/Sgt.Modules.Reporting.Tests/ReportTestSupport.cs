using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application.Ports;

namespace Sgt.Modules.Reporting.Tests;

internal sealed class ClockAt(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow => now;
}

internal sealed class CageByDay(Func<DateOnly, DailyCageSummary> make) : IDailyCageQuery
{
    public int Calls { get; private set; }

    public Task<DailyCageSummary> For(TenantId tenantId, BusinessDay day, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(make(day.Date));
    }
}

internal sealed class FloorByDay(Func<DateOnly, DailyFloorSummary> make) : IDailyFloorQuery
{
    public Task<DailyFloorSummary> For(TenantId tenantId, BusinessDay day, CancellationToken ct) => Task.FromResult(make(day.Date));
}

internal sealed class FigureSource(ReconciliationArea area, params ReconciliationFigure[]? figures) : IReconciliationSource
{
    public ReconciliationArea Area => area;

    public Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ReconciliationFigure>?>(figures);
}
