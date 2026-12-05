using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

public sealed record GetPlayerAccountQuery(TenantId TenantId, Guid PlayerId);

public sealed record PlayerAccountView(Guid PlayerId, IReadOnlyList<AccountBalanceView> Balances);

public sealed class GetPlayerAccountHandler(IPlayerAccountQuery query) : IQueryHandler<GetPlayerAccountQuery, PlayerAccountView>
{
    public async Task<PlayerAccountView> Handle(GetPlayerAccountQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var balances = await query.Balances(request.TenantId, request.PlayerId, ct);
        return new PlayerAccountView(request.PlayerId, balances.Select(b => new AccountBalanceView(b.Instrument.ToString(), b.Currency, b.Amount)).ToList());
    }
}

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki kayıtlar. İstemciye "ticks.guid" olarak döner.</summary>
public sealed record ListAccountTransactionsQuery(TenantId TenantId, Guid PlayerId, AccountTransactionKind? Kind, string? Cursor, int Limit);

public sealed record AccountTransactionPage(IReadOnlyList<AccountTransactionView> Items, string? NextCursor);

public sealed class ListAccountTransactionsHandler(IPlayerAccountQuery query) : IQueryHandler<ListAccountTransactionsQuery, AccountTransactionPage>
{
    public const int MaxLimit = 100;

    public async Task<AccountTransactionPage> Handle(ListAccountTransactionsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var (before, beforeId) = ParseCursor(request.Cursor);
        var rows = await query.List(request.TenantId, request.PlayerId, new AccountTransactionFilter(request.Kind, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].RequestedAt.UtcTicks}.{items[^1].Id}" : null;
        return new AccountTransactionPage(items, next);
    }

    private static (DateTimeOffset? At, Guid? Id) ParseCursor(string? cursor)
    {
        var parts = cursor?.Split('.', 2);
        return parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : (null, null);
    }
}

/// <summary>Kasa ↔ hesap ↔ masa mutabakatı (Spec 017 KK10). From/To iş günü tarihleridir (ikisi de dahil); en çok 31 gün.</summary>
public sealed record GetReconciliationQuery(TenantId TenantId, DateOnly From, DateOnly To);

public sealed class GetReconciliationHandler(IPlayerAccountQuery query) : IQueryHandler<GetReconciliationQuery, AccountReconciliation>
{
    public const int MaxDays = 31;

    public Task<AccountReconciliation> Handle(GetReconciliationQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var to = request.To < request.From ? request.From : request.To;
        to = to > request.From.AddDays(MaxDays - 1) ? request.From.AddDays(MaxDays - 1) : to;
        return query.Reconcile(request.TenantId, BusinessDay.For(request.From).Start, BusinessDay.For(to).End, ct);
    }
}
