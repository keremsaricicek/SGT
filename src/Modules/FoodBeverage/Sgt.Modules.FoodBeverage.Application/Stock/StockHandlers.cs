using System.Security.Cryptography;
using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Application.Stock;

/// <summary>Kapanan adisyonun net satışına göre reçete düşümü (Spec 032 KK3). Düşüm kimliği (adisyon, malzeme) çiftinden türetilir.</summary>
public sealed class StockConsumer(IStockRepository stock)
{
    public async Task<Result> Consume(Tab tab, AuditContext audit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tab);
        var at = tab.ClosedAt ?? throw new InvalidOperationException("Adisyon kapanmadan düşüm yapılamaz.");
        var needs = new SortedDictionary<Guid, decimal>();
        foreach (var sold in tab.Lines.GroupBy(l => l.MenuItemId))
        {
            var quantity = sold.Sum(l => l.Quantity);
            if (quantity <= 0 || await stock.GetRecipe(tab.TenantId, sold.Key, ct) is not { } recipe)
            {
                continue;
            }

            foreach (var line in recipe.Lines)
            {
                needs[line.StockItemId] = needs.GetValueOrDefault(line.StockItemId) + (line.Quantity * quantity);
            }
        }

        foreach (var (itemId, quantity) in needs)
        {
            var item = await stock.GetItem(tab.TenantId, itemId, ct);
            if (item is null)
            {
                return FbErrors.StockItemNotFound;
            }

            var consumed = item.Consume(MovementId(tab.Id, itemId), tab.Id, quantity, audit, at);
            if (consumed.IsFailure)
            {
                return consumed;
            }
        }

        return Result.Success();
    }

    private static Guid MovementId(Guid tabId, Guid itemId)
    {
        Span<byte> data = stackalloc byte[32];
        tabId.TryWriteBytes(data[..16]);
        itemId.TryWriteBytes(data[16..]);
        return new Guid(SHA256.HashData(data)[..16]);
    }
}

/// <summary>ItemId istemci idempotency anahtarıdır.</summary>
public sealed record DefineStockItemCommand(TenantId TenantId, Guid ItemId, string Name, string Unit, AuditContext Audit);

public sealed class DefineStockItemHandler(IStockRepository stock, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<DefineStockItemCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineStockItemCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await stock.GetItem(command.TenantId, command.ItemId, ct) is { } existing)
        {
            return existing.Name == (command.Name ?? string.Empty).Trim() && existing.Unit == (command.Unit ?? string.Empty).Trim() ? existing.Id : FbErrors.DuplicateRequestMismatch;
        }

        var item = StockItem.Define(command.ItemId, command.TenantId, command.Name, command.Unit, command.Audit, clock.UtcNow);
        if (item.IsFailure)
        {
            return item.Error;
        }

        stock.AddItem(item.Value);
        await unitOfWork.Commit(ct);
        return item.Value.Id;
    }
}

/// <summary>MovementId istemci idempotency anahtarıdır.</summary>
public sealed record ReceiveStockCommand(TenantId TenantId, Guid MovementId, Guid StockItemId, decimal Quantity, string Note, AuditContext Audit);

public sealed record WasteStockCommand(TenantId TenantId, Guid MovementId, Guid StockItemId, decimal Quantity, string Note, AuditContext Audit);

public sealed record CountStockCommand(TenantId TenantId, Guid MovementId, Guid StockItemId, decimal Counted, AuditContext Audit);

/// <summary>Stok hareketi komutlarının ortak akışı: idempotency, malzeme, uygula, kaydet.</summary>
internal static class MovementFlow
{
    public static async Task<Result<Guid>> Run(
        IStockRepository stock, IFbUnitOfWork unitOfWork, TenantId tenantId, Guid movementId, Guid itemId, StockMovementKind kind, decimal signedQuantity,
        Func<StockItem, Result> apply, CancellationToken ct)
    {
        if (await stock.GetMovement(tenantId, movementId, ct) is { } existing)
        {
            return existing.StockItemId == itemId && existing.Kind == kind && (signedQuantity == 0m || existing.Quantity == signedQuantity) ? existing.Id : FbErrors.DuplicateRequestMismatch;
        }

        var item = await stock.GetItem(tenantId, itemId, ct);
        if (item is null)
        {
            return FbErrors.StockItemNotFound;
        }

        var result = apply(item);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.Commit(ct);
        return movementId;
    }
}

public sealed class ReceiveStockHandler(IStockRepository stock, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<ReceiveStockCommand, Guid>
{
    public Task<Result<Guid>> Handle(ReceiveStockCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return MovementFlow.Run(
            stock, unitOfWork, command.TenantId, command.MovementId, command.StockItemId, StockMovementKind.Receipt, command.Quantity,
            i => i.Receive(command.MovementId, command.Quantity, command.Note, command.Audit, clock.UtcNow), ct);
    }
}

public sealed class WasteStockHandler(IStockRepository stock, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<WasteStockCommand, Guid>
{
    public Task<Result<Guid>> Handle(WasteStockCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return MovementFlow.Run(
            stock, unitOfWork, command.TenantId, command.MovementId, command.StockItemId, StockMovementKind.Waste, -command.Quantity,
            i => i.Waste(command.MovementId, command.Quantity, command.Note, command.Audit, clock.UtcNow), ct);
    }
}

public sealed class CountStockHandler(IStockRepository stock, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<CountStockCommand, Guid>
{
    public Task<Result<Guid>> Handle(CountStockCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return MovementFlow.Run(
            stock, unitOfWork, command.TenantId, command.MovementId, command.StockItemId, StockMovementKind.CountAdjustment, 0m,
            i => i.Count(command.MovementId, command.Counted, command.Audit, clock.UtcNow), ct);
    }
}

public sealed record RecipeLineInput(Guid StockItemId, decimal Quantity);

public sealed record DefineRecipeCommand(TenantId TenantId, Guid MenuItemId, IReadOnlyList<RecipeLineInput> Lines, AuditContext Audit);

public sealed class DefineRecipeHandler(IMenuRepository menu, IStockRepository stock, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<DefineRecipeCommand>
{
    public async Task<Result> Handle(DefineRecipeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await menu.Get(command.TenantId, command.MenuItemId, ct) is null)
        {
            return FbErrors.ItemNotFound;
        }

        foreach (var line in command.Lines ?? [])
        {
            if (await stock.GetItem(command.TenantId, line.StockItemId, ct) is null)
            {
                return FbErrors.StockItemNotFound;
            }
        }

        var recipe = Recipe.Define(command.TenantId, command.MenuItemId, (command.Lines ?? []).Select(l => new RecipeLine(l.StockItemId, l.Quantity)).ToList(), command.Audit, clock.UtcNow);
        if (recipe.IsFailure)
        {
            return recipe.Error;
        }

        stock.SaveRecipe(recipe.Value);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetRecipeQuery(TenantId TenantId, Guid MenuItemId);

public sealed record RecipeView(Guid MenuItemId, IReadOnlyList<RecipeLineInput> Lines);

public sealed class GetRecipeHandler(IStockRepository stock) : IQueryHandler<GetRecipeQuery, RecipeView?>
{
    public async Task<RecipeView?> Handle(GetRecipeQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var r = await stock.GetRecipe(query.TenantId, query.MenuItemId, ct);
        return r is null ? null : new RecipeView(r.MenuItemId, r.Lines.Select(l => new RecipeLineInput(l.StockItemId, l.Quantity)).ToList());
    }
}

public sealed record ListStockQuery(TenantId TenantId);

public sealed record StockItemView(Guid Id, string Name, string Unit, decimal Balance);

public sealed class ListStockHandler(IStockRepository stock) : IQueryHandler<ListStockQuery, IReadOnlyList<StockItemView>>
{
    public async Task<IReadOnlyList<StockItemView>> Handle(ListStockQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await stock.ListItems(query.TenantId, ct)).Select(i => new StockItemView(i.Id, i.Name, i.Unit, i.Balance)).ToList();
    }
}

public sealed record ListMovementsQuery(TenantId TenantId, Guid StockItemId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record MovementView(Guid Id, string Kind, decimal Quantity, Guid SourceId, string Note, Guid ActorId, DateTimeOffset At);

public sealed record MovementPage(IReadOnlyList<MovementView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListMovementsHandler(IStockRepository stock) : IQueryHandler<ListMovementsQuery, MovementPage>
{
    private const int MaxTake = 100;

    public async Task<MovementPage> Handle(ListMovementsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        var rows = await stock.ListMovements(query.TenantId, new MovementPageRequest(query.StockItemId, query.BeforeAt, query.BeforeId, take), ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new MovementPage(
            page.Select(m => new MovementView(m.Id, m.Kind.ToString(), m.Quantity, m.SourceId, m.Note, m.Audit.Actor.Value, m.At)).ToList(),
            more ? page[^1].At : null,
            more ? page[^1].Id : null);
    }
}
