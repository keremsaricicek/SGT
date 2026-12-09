using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.TableOps;

public enum TableOpsFamily
{
    Movements,
    Drops,
}

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki kayıtlar; "ticks.guid".</summary>
public sealed record ListTableOperationsQuery(TenantId TenantId, TableOpsFamily Family, DecisionStatus? Status, Guid? DropSessionId, string? Cursor, int Limit);

public sealed record TableOperationPage(IReadOnlyList<VaultOperationView> Items, string? NextCursor);

public sealed class ListTableOperationsHandler(ITableOpsQuery query) : IQueryHandler<ListTableOperationsQuery, TableOperationPage>
{
    public const int MaxLimit = 100;

    private static readonly VaultOperationKind[] Movements = [VaultOperationKind.TableFill, VaultOperationKind.TableCredit];
    private static readonly VaultOperationKind[] Drops = [VaultOperationKind.TableDrop, VaultOperationKind.TableDropCorrection];

    public async Task<TableOperationPage> Handle(ListTableOperationsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var (before, beforeId) = Cursors.Parse(request.Cursor);
        var rows = await query.ListOperations(
            request.TenantId,
            new TableOpsFilter(request.Family == TableOpsFamily.Movements ? Movements : Drops, request.Status, request.DropSessionId, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new TableOperationPage(items, rows.Count > limit ? $"{items[^1].RequestedAt.UtcTicks}.{items[^1].Id}" : null);
    }
}

public sealed record GetTableStockQuery(TenantId TenantId);

public sealed record TableStockResult(IReadOnlyList<TableStockLine> Lines);

public sealed class GetTableStockHandler(ITableOpsQuery query) : IQueryHandler<GetTableStockQuery, TableStockResult>
{
    public async Task<TableStockResult> Handle(GetTableStockQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new TableStockResult(await query.Stock(request.TenantId, ct));
    }
}

public sealed record ListDropSessionsQuery(TenantId TenantId, string? Cursor, int Limit);

public sealed record DropSessionPage(IReadOnlyList<DropSessionView> Items, string? NextCursor);

public sealed class ListDropSessionsHandler(ITableOpsQuery query) : IQueryHandler<ListDropSessionsQuery, DropSessionPage>
{
    public async Task<DropSessionPage> Handle(ListDropSessionsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 30 : request.Limit, 1, 100);
        var (before, beforeId) = Cursors.Parse(request.Cursor);
        var rows = await query.ListSessions(request.TenantId, before, beforeId, limit + 1, ct);
        var items = rows.Take(limit).ToList();
        return new DropSessionPage(items, rows.Count > limit ? $"{items[^1].OpenedAt.UtcTicks}.{items[^1].Id}" : null);
    }
}

internal static class Cursors
{
    public static (DateTimeOffset? At, Guid? Id) Parse(string? cursor)
    {
        var parts = cursor?.Split('.', 2);
        return parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : (null, null);
    }
}
