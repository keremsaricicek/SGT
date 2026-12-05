using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

public sealed class ListShiftsTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    [Fact]
    public async Task Default_Is_Open_And_Take_Is_Clamped_With_Cursor()
    {
        var query = new FakeList(5);
        var handler = new ListShiftsHandler(query);

        var page = (await handler.Handle(new ListShiftsQuery(Tenant, null, null, null, 2), default)).Value;

        Assert.True(query.LastOpen);
        Assert.Equal(3, query.LastTake); // limit + 1
        Assert.Equal(2, page.Items.Count);
        Assert.NotNull(page.NextBeforeId);

        await handler.Handle(new ListShiftsQuery(Tenant, "all", null, null, 100_000), default);
        Assert.Null(query.LastOpen);
        Assert.Equal(101, query.LastTake);
    }

    [Fact]
    public async Task Unknown_Status_Is_Rejected()
    {
        var result = await new ListShiftsHandler(new FakeList(0)).Handle(new ListShiftsQuery(Tenant, "bogus", null, null, 10), default);
        Assert.Equal(FinanceErrors.InvalidShiftStatus, result.Error);
    }

    private sealed class FakeList(int count) : IShiftListQuery
    {
        public bool? LastOpen { get; private set; } = false;

        public int LastTake { get; private set; }

        public Task<IReadOnlyList<ShiftListItem>> List(TenantId tenantId, bool? open, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
        {
            LastOpen = open;
            LastTake = take;
            return Task.FromResult<IReadOnlyList<ShiftListItem>>(Enumerable.Range(0, Math.Min(count, take))
                .Select(i => new ShiftListItem(Guid.NewGuid(), Guid.NewGuid(), "T" + i, DateTimeOffset.UnixEpoch.AddHours(-i), null)).ToList());
        }
    }
}
