using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.FoodBeverage.Application.Menu;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Application.Stock;
using Sgt.Modules.FoodBeverage.Application.Tabs;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.FoodBeverage.Infrastructure.Persistence;

namespace Sgt.Modules.FoodBeverage.Infrastructure;

public static class FoodBeverageInfrastructureModule
{
    public static IServiceCollection AddFoodBeverageModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<FbDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", FbDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<FbDbContext>("FoodBeverage");
        services.AddIntegrationEventType<FbTabChangedV1>();
        services.AddIntegrationEventType<FbMenuChangedV1>();
        services.AddIntegrationEventType<FbStockChangedV1>();
        services.AddIntegrationEventType<FbCashReceivedV1>();
        services.AddIntegrationEventType<FbCompRedeemedV1>();
        services.AddIntegrationEventType<FbRoomChargeRequestedV1>();
        services.AddIntegrationEventType<FbPaymentCorrectedV1>();

        services.AddScoped<TrackedFb>();
        services.AddScoped<IOutletRepository, OutletRepository>();
        services.AddScoped<IMenuRepository, MenuRepository>();
        services.AddScoped<ITabRepository, TabRepository>();
        services.AddScoped<IPaymentCorrectionRepository, PaymentCorrectionRepository>();
        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IFbReportQuery, FbReportQuery>();
        services.AddScoped<IFbUnitOfWork, FbUnitOfWork>();
        services.AddScoped<StockConsumer>();
        services.AddScoped<CompPaymentGuard>();

        services.AddScoped<ICommandHandler<DefineOutletCommand, Guid>, DefineOutletHandler>();
        services.AddScoped<IQueryHandler<ListOutletsQuery, IReadOnlyList<OutletView>>, ListOutletsHandler>();
        services.AddScoped<ICommandHandler<DefineMenuItemCommand, Guid>, DefineMenuItemHandler>();
        services.AddScoped<ICommandHandler<ChangeMenuItemPriceCommand>, ChangeMenuItemPriceHandler>();
        services.AddScoped<ICommandHandler<SetMenuItemActiveCommand>, SetMenuItemActiveHandler>();
        services.AddScoped<IQueryHandler<ListMenuQuery, IReadOnlyList<MenuItemView>>, ListMenuHandler>();

        services.AddScoped<ICommandHandler<OpenTabCommand, Guid>, OpenTabHandler>();
        services.AddScoped<ICommandHandler<AddTabLineCommand, Guid>, AddTabLineHandler>();
        services.AddScoped<ICommandHandler<RequestLineVoidCommand, Guid>, RequestLineVoidHandler>();
        services.AddScoped<ICommandHandler<DecideLineVoidCommand>, DecideLineVoidHandler>();
        services.AddScoped<ICommandHandler<RequestPaymentCorrectionCommand, Guid>, RequestPaymentCorrectionHandler>();
        services.AddScoped<ICommandHandler<DecidePaymentCorrectionCommand>, DecidePaymentCorrectionHandler>();
        services.AddScoped<IQueryHandler<ListPaymentCorrectionsQuery, IReadOnlyList<PaymentCorrectionView>>, ListPaymentCorrectionsHandler>();
        services.AddScoped<ICommandHandler<AssignTabPlaceCommand>, AssignTabPlaceHandler>();
        services.AddScoped<ICommandHandler<CloseTabCommand>, CloseTabHandler>();
        services.AddScoped<IQueryHandler<GetTabQuery, TabView?>, GetTabHandler>();
        services.AddScoped<IQueryHandler<ListTabsQuery, TabPage>, ListTabsHandler>();

        services.AddScoped<ICommandHandler<DefineStockItemCommand, Guid>, DefineStockItemHandler>();
        services.AddScoped<ICommandHandler<ReceiveStockCommand, Guid>, ReceiveStockHandler>();
        services.AddScoped<ICommandHandler<WasteStockCommand, Guid>, WasteStockHandler>();
        services.AddScoped<ICommandHandler<CountStockCommand, Guid>, CountStockHandler>();
        services.AddScoped<ICommandHandler<DefineRecipeCommand>, DefineRecipeHandler>();
        services.AddScoped<IQueryHandler<GetRecipeQuery, RecipeView?>, GetRecipeHandler>();
        services.AddScoped<IQueryHandler<ListStockQuery, IReadOnlyList<StockItemView>>, ListStockHandler>();
        services.AddScoped<IQueryHandler<ListMovementsQuery, MovementPage>, ListMovementsHandler>();
        return services;
    }

    public static Task MigrateFoodBeverageDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<FbDbContext>().Database.MigrateAsync(ct);
    }
}
