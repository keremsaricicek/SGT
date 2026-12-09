using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Cage;

/// <summary>Status: "open" (varsayılan), "closed" veya "all". İmleç: (BeforeAt, BeforeId) = son görülen açılış zamanı ve kimlik.</summary>
public sealed record ListShiftsQuery(TenantId TenantId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

/// <summary>Vardiya seçicisi satırı: yalnız kimlik, terminal ve zamanlar (kişisel veri yok).</summary>
public sealed record ShiftListItem(Guid ShiftId, Guid CashierId, string Terminal, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt);

/// <summary>NextBeforeAt/NextBeforeId: sonraki sayfa için imleç; son sayfada null.</summary>
public sealed record ShiftListPage(IReadOnlyList<ShiftListItem> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListShiftsHandler(IShiftListQuery shifts) : IQueryHandler<ListShiftsQuery, Result<ShiftListPage>>
{
    private const int MaxTake = 100;

    public async Task<Result<ShiftListPage>> Handle(ListShiftsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var status = (query.Status ?? "open").ToLowerInvariant();
        if (status is not ("open" or "closed" or "all"))
        {
            return FinanceErrors.InvalidShiftStatus;
        }

        bool? open = status == "all" ? null : status == "open";
        var take = Math.Clamp(query.Take, 1, MaxTake);
        var rows = await shifts.List(query.TenantId, open, query.BeforeAt, query.BeforeId, take + 1, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new ShiftListPage(page, more ? page[^1].OpenedAt : null, more ? page[^1].ShiftId : null);
    }
}
