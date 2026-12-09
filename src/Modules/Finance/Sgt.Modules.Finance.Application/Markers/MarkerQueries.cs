using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;

namespace Sgt.Modules.Finance.Application.Markers;

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki kayıtlar; istemciye "ticks.guid" olarak döner. Status verilmezse hepsi.</summary>
public sealed record ListMarkersQuery(TenantId TenantId, Guid? PlayerId, MarkerListStatus? Status, string? Cursor, int Limit);

public sealed record MarkerPage(IReadOnlyList<MarkerView> Items, string? NextCursor);

public sealed class ListMarkersHandler(IMarkerQuery query, IClock clock) : IQueryHandler<ListMarkersQuery, MarkerPage>
{
    public const int MaxLimit = 100;

    public async Task<MarkerPage> Handle(ListMarkersQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var (before, beforeId) = Cursor.Parse(request.Cursor);
        var rows = await query.List(request.TenantId, new MarkerFilter(request.PlayerId, request.Status, clock.LocalToday(), before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new MarkerPage(items, rows.Count > limit ? Cursor.Format(items[^1].RequestedAt, items[^1].Id) : null);
    }
}

internal static class Cursor
{
    public static string Format(DateTimeOffset at, Guid id) => $"{at.UtcTicks}.{id}";

    public static (DateTimeOffset? At, Guid? Id) Parse(string? cursor)
    {
        var parts = cursor?.Split('.', 2);
        return parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : (null, null);
    }
}
