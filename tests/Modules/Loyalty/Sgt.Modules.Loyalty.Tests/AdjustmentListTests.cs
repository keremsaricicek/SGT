using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Adjustments;
using Sgt.Modules.Loyalty.Application.Ports;

namespace Sgt.Modules.Loyalty.Tests;

/// <summary>Spec 008 KK5: onay bekleyen puan düzeltme listesi; varsayılan Pending, sayfalı, durum filtresi doğrulanır.</summary>
public sealed class AdjustmentListTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Default_lists_pending_only_newest_first_with_cursor()
    {
        var reader = new Reader();
        for (var i = 0; i < 3; i++)
        {
            reader.Rows.Add(Row(i, "Pending"));
        }

        reader.Rows.Add(Row(9, "Approved"));
        var handler = new ListPointsAdjustmentsHandler(reader);

        var first = (await handler.Handle(new ListPointsAdjustmentsQuery(Tenant, null, null, null, 2), default)).Value;
        var second = (await handler.Handle(new ListPointsAdjustmentsQuery(Tenant, null, first.NextBeforeAt, first.NextBeforeId, 2), default)).Value;

        Assert.Equal(2, first.Items.Count);
        Assert.All(first.Items.Concat(second.Items), i => Assert.Equal("Pending", i.Status));
        Assert.Equal(3, first.Items.Concat(second.Items).Select(i => i.Id).Distinct().Count());
        Assert.True(first.Items[0].RequestedAt > first.Items[1].RequestedAt);
        Assert.Null(second.NextBeforeId);
    }

    [Fact]
    public async Task Status_filter_accepts_all_and_rejects_unknown_values_and_other_tenants_are_invisible()
    {
        var reader = new Reader();
        reader.Rows.Add(Row(1, "Pending"));
        reader.Rows.Add(Row(2, "Rejected"));
        var handler = new ListPointsAdjustmentsHandler(reader);

        var all = (await handler.Handle(new ListPointsAdjustmentsQuery(Tenant, "all", null, null, 50), default)).Value;
        var bad = await handler.Handle(new ListPointsAdjustmentsQuery(Tenant, "Bogus", null, null, 50), default);
        var other = (await handler.Handle(new ListPointsAdjustmentsQuery(new TenantId(Guid.NewGuid()), "All", null, null, 50), default)).Value;

        Assert.Equal(2, all.Items.Count);
        Assert.Equal(ListPointsAdjustmentsHandler.InvalidStatus, bad.Error);
        Assert.Empty(other.Items);
    }

    private static AdjustmentRow Row(int i, string status) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 100 + i, "Düzeltme", status, T0.AddMinutes(i), Guid.NewGuid(), null, null);

    private sealed class Reader : IAdjustmentReader
    {
        public List<AdjustmentRow> Rows { get; } = [];

        public Task<IReadOnlyList<AdjustmentRow>> List(TenantId tenantId, AdjustmentPageRequest page, CancellationToken ct)
        {
            IEnumerable<AdjustmentRow> q = tenantId == Tenant ? Rows : [];
            if (page.Status is { } s)
            {
                q = q.Where(r => r.Status == s.ToString());
            }

            if (page.BeforeAt is { } at && page.BeforeId is { } id)
            {
                q = q.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
            }

            return Task.FromResult<IReadOnlyList<AdjustmentRow>>(q.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take + 1).ToList());
        }
    }
}
