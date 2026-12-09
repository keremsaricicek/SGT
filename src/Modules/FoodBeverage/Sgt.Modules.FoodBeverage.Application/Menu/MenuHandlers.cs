using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Application.Menu;

/// <summary>OutletId istemci idempotency anahtarıdır. Kind: CasinoBar, Restaurant.</summary>
public sealed record DefineOutletCommand(TenantId TenantId, Guid OutletId, string Code, string Name, string Kind, AuditContext Audit);

/// <summary>Yer tanımlar (Spec 031 KK1).</summary>
public sealed class DefineOutletHandler(IOutletRepository outlets, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<DefineOutletCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineOutletCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.TryParse<OutletKind>(command.Kind, true, out var kind) || !Enum.IsDefined(kind))
        {
            return FbErrors.InvalidOutletKind;
        }

        if (await outlets.Get(command.TenantId, command.OutletId, ct) is { } existing)
        {
            return string.Equals(existing.Code, (command.Code ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) && existing.Name == (command.Name ?? string.Empty).Trim() && existing.Kind == kind
                ? existing.Id
                : FbErrors.DuplicateRequestMismatch;
        }

        var outlet = Outlet.Define(command.OutletId, command.TenantId, command.Code, command.Name, kind, command.Audit, clock.UtcNow);
        if (outlet.IsFailure)
        {
            return outlet.Error;
        }

        if (await outlets.CodeExists(command.TenantId, outlet.Value.Code, ct))
        {
            return FbErrors.CodeTaken;
        }

        outlets.Add(outlet.Value);
        await unitOfWork.Commit(ct);
        return outlet.Value.Id;
    }
}

public sealed record ListOutletsQuery(TenantId TenantId);

public sealed record OutletView(Guid Id, string Code, string Name, string Kind);

public sealed class ListOutletsHandler(IOutletRepository outlets) : IQueryHandler<ListOutletsQuery, IReadOnlyList<OutletView>>
{
    public async Task<IReadOnlyList<OutletView>> Handle(ListOutletsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await outlets.List(query.TenantId, ct)).Select(o => new OutletView(o.Id, o.Code, o.Name, o.Kind.ToString())).ToList();
    }
}

/// <summary>ItemId istemci idempotency anahtarıdır. Price KDV dahil (brüt); TaxRatePercent yalnız bilgi amaçlıdır.</summary>
public sealed record DefineMenuItemCommand(
    TenantId TenantId, Guid ItemId, string Name, string Category, string Currency, decimal Price, decimal TaxRatePercent, AuditContext Audit);

public sealed class DefineMenuItemHandler(IMenuRepository menu, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<DefineMenuItemCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineMenuItemCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var currency = (command.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return FbErrors.UnsupportedCurrency;
        }

        if (await menu.Get(command.TenantId, command.ItemId, ct) is { } existing)
        {
            return existing.Name == (command.Name ?? string.Empty).Trim() && existing.Category == (command.Category ?? string.Empty).Trim()
                && existing.Price.Currency == currency && existing.Price.Amount == command.Price && existing.TaxRatePercent == command.TaxRatePercent
                ? existing.Id
                : FbErrors.DuplicateRequestMismatch;
        }

        var item = MenuItem.Define(command.ItemId, command.TenantId, command.Name, command.Category, Money.Of(command.Price, currency), command.TaxRatePercent, command.Audit, clock.UtcNow);
        if (item.IsFailure)
        {
            return item.Error;
        }

        menu.Add(item.Value);
        await unitOfWork.Commit(ct);
        return item.Value.Id;
    }
}

public sealed record ChangeMenuItemPriceCommand(TenantId TenantId, Guid ItemId, string Currency, decimal Price, decimal TaxRatePercent, AuditContext Audit);

public sealed class ChangeMenuItemPriceHandler(IMenuRepository menu, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<ChangeMenuItemPriceCommand>
{
    public async Task<Result> Handle(ChangeMenuItemPriceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var currency = (command.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return FbErrors.UnsupportedCurrency;
        }

        var item = await menu.Get(command.TenantId, command.ItemId, ct);
        if (item is null)
        {
            return FbErrors.ItemNotFound;
        }

        var result = item.ChangePrice(Money.Of(command.Price, currency), command.TaxRatePercent, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record SetMenuItemActiveCommand(TenantId TenantId, Guid ItemId, bool Active, AuditContext Audit);

public sealed class SetMenuItemActiveHandler(IMenuRepository menu, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<SetMenuItemActiveCommand>
{
    public async Task<Result> Handle(SetMenuItemActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = await menu.Get(command.TenantId, command.ItemId, ct);
        if (item is null)
        {
            return FbErrors.ItemNotFound;
        }

        item.SetActive(command.Active, command.Audit, clock.UtcNow);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListMenuQuery(TenantId TenantId, bool ActiveOnly);

public sealed record MenuItemView(Guid Id, string Name, string Category, string Currency, decimal Price, decimal TaxRatePercent, bool IsActive);

public sealed class ListMenuHandler(IMenuRepository menu) : IQueryHandler<ListMenuQuery, IReadOnlyList<MenuItemView>>
{
    public async Task<IReadOnlyList<MenuItemView>> Handle(ListMenuQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await menu.List(query.TenantId, query.ActiveOnly, ct))
            .Select(i => new MenuItemView(i.Id, i.Name, i.Category, i.Price.Currency, i.Price.Amount, i.TaxRatePercent, i.IsActive)).ToList();
    }
}
