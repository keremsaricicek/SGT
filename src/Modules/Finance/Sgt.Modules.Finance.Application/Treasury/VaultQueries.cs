using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Treasury;

public sealed record GetVaultStockQuery(TenantId TenantId);

public sealed record VaultStock(IReadOnlyList<VaultLineView> Balances);

public sealed class GetVaultStockHandler(IVaultQuery query) : IQueryHandler<GetVaultStockQuery, VaultStock>
{
    public async Task<VaultStock> Handle(GetVaultStockQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var stock = await query.Stock(request.TenantId, ct);
        return new VaultStock(stock.Select(s => new VaultLineView(s.Instrument.ToString(), s.Currency, s.Amount)).ToList());
    }
}

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki kayıtlar. İstemciye "ticks.guid" olarak döner.</summary>
public sealed record ListVaultOperationsQuery(TenantId TenantId, DecisionStatus? Status, VaultOperationKind? Kind, string? Cursor, int Limit);

public sealed record VaultOperationPage(IReadOnlyList<VaultOperationView> Items, string? NextCursor);

public sealed class ListVaultOperationsHandler(IVaultQuery query) : IQueryHandler<ListVaultOperationsQuery, VaultOperationPage>
{
    public const int MaxLimit = 100;

    public async Task<VaultOperationPage> Handle(ListVaultOperationsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var (before, beforeId) = ParseCursor(request.Cursor);
        var rows = await query.List(request.TenantId, new VaultOperationFilter(request.Status, request.Kind, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].RequestedAt.UtcTicks}.{items[^1].Id}" : null;
        return new VaultOperationPage(items, next);
    }

    private static (DateTimeOffset? At, Guid? Id) ParseCursor(string? cursor)
    {
        var parts = cursor?.Split('.', 2);
        return parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : (null, null);
    }
}
