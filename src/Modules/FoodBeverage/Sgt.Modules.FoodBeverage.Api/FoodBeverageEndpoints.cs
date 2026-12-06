using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.FoodBeverage.Application.Menu;
using Sgt.Modules.FoodBeverage.Application.Stock;
using Sgt.Modules.FoodBeverage.Application.Tabs;

namespace Sgt.Modules.FoodBeverage.Api;

/// <summary>OutletId idempotency anahtarı. Kind: CasinoBar, Restaurant.</summary>
public sealed record DefineOutletRequest(Guid OutletId, string Code, string Name, string Kind, string ReasonCode);

/// <summary>ItemId idempotency anahtarı. Price KDV dahil (brüt); TaxRatePercent yalnız bilgi amaçlıdır.</summary>
public sealed record DefineMenuItemRequest(Guid ItemId, string Name, string Category, string Currency, decimal Price, decimal TaxRatePercent, string ReasonCode);

public sealed record ChangePriceRequest(string Currency, decimal Price, decimal TaxRatePercent, string ReasonCode);

public sealed record SetActiveRequest(bool Active, string ReasonCode);

/// <summary>TabId idempotency anahtarı. Place: masa veya makine etiketi.</summary>
public sealed record OpenTabRequest(Guid TabId, Guid OutletId, string Place, string Currency, Guid? PlayerId, string ReasonCode);

/// <summary>LineId idempotency anahtarı.</summary>
public sealed record AddLineRequest(Guid LineId, Guid MenuItemId, int Quantity, string ReasonCode);

/// <summary>RequestId idempotency anahtarı. Note'a kişisel/sağlık verisi yazılmaz.</summary>
public sealed record VoidLineRequest(Guid RequestId, Guid LineId, string Note, string ReasonCode);

public sealed record PaymentCorrectionRequest(Guid RequestId, string Note, string ReasonCode);

public sealed record VoidDecisionRequest(bool Approve, string ReasonCode);

public sealed record AssignPlaceRequest(string Place, string ReasonCode);

/// <summary>Method: Cash, Comp (PlayerId), RoomCharge (RoomReference). PaymentId idempotency anahtarı.</summary>
public sealed record PaymentRequest(Guid PaymentId, string Method, decimal Amount, Guid? PlayerId, string? RoomReference);

public sealed record CloseTabRequest(IReadOnlyList<PaymentRequest> Payments, string ReasonCode);

/// <summary>ItemId idempotency anahtarı.</summary>
public sealed record DefineStockItemRequest(Guid ItemId, string Name, string Unit, string ReasonCode);

/// <summary>MovementId idempotency anahtarı. Note'a kişisel/sağlık verisi yazılmaz.</summary>
public sealed record ReceiveStockRequest(Guid MovementId, Guid StockItemId, decimal Quantity, string? Note, string ReasonCode);

public sealed record WasteStockRequest(Guid MovementId, Guid StockItemId, decimal Quantity, string Note, string ReasonCode);

public sealed record CountStockRequest(Guid MovementId, Guid StockItemId, decimal Counted, string ReasonCode);

public sealed record RecipeRequest(IReadOnlyList<RecipeLineInput> Lines, string ReasonCode);

/// <summary>F&amp;B ekranları (Spec 031–033).</summary>
public static class FoodBeverageEndpoints
{
    public static IEndpointRouteBuilder MapFoodBeverageEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/fb").RequireAuthorization(SgtClaims.Policy).WithTags("FoodBeverage");
        MapMenu(api);
        MapTabs(api);
        MapStock(api);
        return app;
    }

    private static void MapMenu(RouteGroupBuilder api)
    {
        api.MapPost("/outlets", async (DefineOutletRequest b, IRequestContext r, ICommandHandler<DefineOutletCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineOutletCommand(r.TenantId, b.OutletId, b.Code, b.Name, b.Kind, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/outlets/{id}", new CreatedId(id)))))
            .RequirePermission("fb.outlets:define").ProducesCreatedCommand();

        api.MapGet("/outlets", async (IRequestContext r, IQueryHandler<ListOutletsQuery, IReadOnlyList<OutletView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListOutletsQuery(r.TenantId), ct)))
            .RequirePermission("fb.outlets:view").Produces<IReadOnlyList<OutletView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/menu", async (DefineMenuItemRequest b, IRequestContext r, ICommandHandler<DefineMenuItemCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineMenuItemCommand(r.TenantId, b.ItemId, b.Name, b.Category, b.Currency, b.Price, b.TaxRatePercent, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/menu/{id}", new CreatedId(id)))))
            .RequirePermission("fb.menu:define").ProducesCreatedCommand();

        api.MapPost("/menu/{itemId:guid}/price", async (Guid itemId, ChangePriceRequest b, IRequestContext r, ICommandHandler<ChangeMenuItemPriceCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new ChangeMenuItemPriceCommand(r.TenantId, itemId, b.Currency, b.Price, b.TaxRatePercent, a), ct)).ToHttp()))
            .RequirePermission("fb.menu:define").ProducesNoContentCommand();

        api.MapPost("/menu/{itemId:guid}/active", async (Guid itemId, SetActiveRequest b, IRequestContext r, ICommandHandler<SetMenuItemActiveCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new SetMenuItemActiveCommand(r.TenantId, itemId, b.Active, a), ct)).ToHttp()))
            .RequirePermission("fb.menu:define").ProducesNoContentCommand();

        api.MapGet("/menu", async (bool? activeOnly, IRequestContext r, IQueryHandler<ListMenuQuery, IReadOnlyList<MenuItemView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListMenuQuery(r.TenantId, activeOnly ?? false), ct)))
            .RequirePermission("fb.menu:view").Produces<IReadOnlyList<MenuItemView>>(StatusCodes.Status200OK).ProducesQueryProblems();
    }

    private static void MapTabs(RouteGroupBuilder api)
    {
        api.MapPost("/tabs", async (OpenTabRequest b, IRequestContext r, ICommandHandler<OpenTabCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new OpenTabCommand(r.TenantId, b.TabId, b.OutletId, b.Place, b.Currency, b.PlayerId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/tabs/{id}", new CreatedId(id)))))
            .RequirePermission("fb.tabs:open").ProducesCreatedCommand();

        api.MapGet("/tabs", async (Guid? outletId, string? status, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext r, IQueryHandler<ListTabsQuery, TabPage> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListTabsQuery(r.TenantId, outletId, status, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("fb.tabs:view").Produces<TabPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/tabs/{tabId:guid}", async (Guid tabId, IRequestContext r, IQueryHandler<GetTabQuery, TabView?> h, CancellationToken ct) =>
            await h.Handle(new GetTabQuery(r.TenantId, tabId), ct) is { } tab ? Results.Ok(tab) : ResultHttpExtensions.Problem(Domain.FbErrors.TabNotFound))
            .RequirePermission("fb.tabs:view").Produces<TabView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapPost("/tabs/{tabId:guid}/lines", async (Guid tabId, AddLineRequest b, IRequestContext r, ICommandHandler<AddTabLineCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new AddTabLineCommand(r.TenantId, tabId, b.LineId, b.MenuItemId, b.Quantity, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/tabs/{tabId}/lines/{id}", new CreatedId(id)))))
            .RequirePermission("fb.tabs:add_line").ProducesCreatedCommand();

        api.MapPost("/tabs/{tabId:guid}/voids", async (Guid tabId, VoidLineRequest b, IRequestContext r, ICommandHandler<RequestLineVoidCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RequestLineVoidCommand(r.TenantId, tabId, b.RequestId, b.LineId, b.Note, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/tabs/{tabId}/voids/{id}", new CreatedId(id)))))
            .RequirePermission("fb.tabs:void_request").ProducesCreatedCommand();

        api.MapPost("/tabs/{tabId:guid}/voids/{requestId:guid}/decision", async (Guid tabId, Guid requestId, VoidDecisionRequest b, IRequestContext r, ICommandHandler<DecideLineVoidCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecideLineVoidCommand(r.TenantId, tabId, requestId, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("fb.tabs:void_approve").ProducesNoContentCommand();

        api.MapPost("/tabs/{tabId:guid}/payments/{paymentId:guid}/corrections", async (Guid tabId, Guid paymentId, PaymentCorrectionRequest b, IRequestContext r, ICommandHandler<RequestPaymentCorrectionCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RequestPaymentCorrectionCommand(r.TenantId, tabId, paymentId, b.RequestId, b.Note, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/tabs/{tabId}/payment-corrections/{id}", new CreatedId(id)))))
            .RequirePermission("fb.tabs:correct_payment").ProducesCreatedCommand();

        api.MapGet("/tabs/{tabId:guid}/payment-corrections", async (Guid tabId, IRequestContext r, IQueryHandler<ListPaymentCorrectionsQuery, IReadOnlyList<PaymentCorrectionView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListPaymentCorrectionsQuery(r.TenantId, tabId), ct)))
            .RequirePermission("fb.tabs:view").Produces<IReadOnlyList<PaymentCorrectionView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/tabs/{tabId:guid}/payment-corrections/{requestId:guid}/decision", async (Guid tabId, Guid requestId, VoidDecisionRequest b, IRequestContext r, ICommandHandler<DecidePaymentCorrectionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecidePaymentCorrectionCommand(r.TenantId, tabId, requestId, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("fb.tabs:approve_payment_correction").ProducesNoContentCommand();

        api.MapPost("/tabs/{tabId:guid}/place", async (Guid tabId, AssignPlaceRequest b, IRequestContext r, ICommandHandler<AssignTabPlaceCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new AssignTabPlaceCommand(r.TenantId, tabId, b.Place, a), ct)).ToHttp()))
            .RequirePermission("fb.tabs:assign").ProducesNoContentCommand();

        api.MapPost("/tabs/{tabId:guid}/close", async (Guid tabId, CloseTabRequest b, IRequestContext r, ICommandHandler<CloseTabCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new CloseTabCommand(r.TenantId, tabId, (b.Payments ?? []).Select(p => new PaymentLine(p.PaymentId, p.Method, p.Amount, p.PlayerId, p.RoomReference)).ToList(), a), ct)).ToHttp()))
            .RequirePermission("fb.tabs:close").ProducesNoContentCommand();
    }

    private static void MapStock(RouteGroupBuilder api)
    {
        api.MapPost("/stock/items", async (DefineStockItemRequest b, IRequestContext r, ICommandHandler<DefineStockItemCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineStockItemCommand(r.TenantId, b.ItemId, b.Name, b.Unit, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/stock/items/{id}", new CreatedId(id)))))
            .RequirePermission("fb.stock:receive").ProducesCreatedCommand();

        api.MapGet("/stock/items", async (IRequestContext r, IQueryHandler<ListStockQuery, IReadOnlyList<StockItemView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListStockQuery(r.TenantId), ct)))
            .RequirePermission("fb.stock:view").Produces<IReadOnlyList<StockItemView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/stock/items/{itemId:guid}/movements", async (Guid itemId, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext r, IQueryHandler<ListMovementsQuery, MovementPage> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListMovementsQuery(r.TenantId, itemId, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("fb.stock:view").Produces<MovementPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/stock/receipts", async (ReceiveStockRequest b, IRequestContext r, ICommandHandler<ReceiveStockCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new ReceiveStockCommand(r.TenantId, b.MovementId, b.StockItemId, b.Quantity, b.Note ?? string.Empty, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/stock/movements/{id}", new CreatedId(id)))))
            .RequirePermission("fb.stock:receive").ProducesCreatedCommand();

        api.MapPost("/stock/counts", async (CountStockRequest b, IRequestContext r, ICommandHandler<CountStockCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CountStockCommand(r.TenantId, b.MovementId, b.StockItemId, b.Counted, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/stock/movements/{id}", new CreatedId(id)))))
            .RequirePermission("fb.stock:count").ProducesCreatedCommand();

        api.MapPost("/stock/waste", async (WasteStockRequest b, IRequestContext r, ICommandHandler<WasteStockCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new WasteStockCommand(r.TenantId, b.MovementId, b.StockItemId, b.Quantity, b.Note, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/fb/stock/movements/{id}", new CreatedId(id)))))
            .RequirePermission("fb.stock:waste").ProducesCreatedCommand();

        api.MapPut("/recipes/{menuItemId:guid}", async (Guid menuItemId, RecipeRequest b, IRequestContext r, ICommandHandler<DefineRecipeCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineRecipeCommand(r.TenantId, menuItemId, b.Lines ?? [], a), ct)).ToHttp()))
            .RequirePermission("fb.recipes:define").ProducesNoContentCommand();

        api.MapGet("/recipes/{menuItemId:guid}", async (Guid menuItemId, IRequestContext r, IQueryHandler<GetRecipeQuery, RecipeView?> h, CancellationToken ct) =>
            await h.Handle(new GetRecipeQuery(r.TenantId, menuItemId), ct) is { } recipe ? Results.Ok(recipe) : Results.NoContent())
            .RequirePermission("fb.recipes:view").Produces<RecipeView>(StatusCodes.Status200OK).Produces(StatusCodes.Status204NoContent).ProducesQueryProblems();
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
