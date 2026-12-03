using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Treasury;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Infrastructure.Persistence;

namespace Sgt.Modules.Finance.Infrastructure;

public static class FinanceInfrastructureModule
{
    public static IServiceCollection AddFinanceModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<FinanceDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", FinanceDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<FinanceDbContext>("Finance");
        services.AddIntegrationEventType<CageShiftChangedV1>();
        services.AddIntegrationEventType<VaultOperationChangedV1>();
        services.AddIntegrationEventType<PlayerAccountChangedV1>();

        services.AddScoped<TrackedShifts>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IFinanceUnitOfWork, FinanceUnitOfWork>();
        services.AddScoped<CageOperation>();
        services.AddScoped<IDailyCageQuery, DailyCageQuery>();
        services.AddScoped<ICageAdjustmentRepository, CageAdjustmentRepository>();
        services.AddScoped<ICommandHandler<RequestCageAdjustmentCommand, Guid>, RequestCageAdjustmentHandler>();
        services.AddScoped<ICommandHandler<DecideCageAdjustmentCommand>, DecideCageAdjustmentHandler>();

        services.AddScoped<ICommandHandler<OpenShiftCommand, Guid>, OpenShiftHandler>();
        services.AddScoped<ICommandHandler<CloseShiftCommand>, CloseShiftHandler>();
        services.AddScoped<SellChipsHandler>();
        services.AddScoped<RedeemChipsHandler>();
        services.AddScoped<ExchangeForeignToBaseHandler>();
        services.AddScoped<ExchangeBaseToForeignHandler>();
        services.AddScoped<IQueryHandler<GetShiftSummaryQuery, ShiftSummary?>, GetShiftSummaryHandler>();
        services.AddScoped<IQueryHandler<GetMyOpenShiftQuery, Guid?>, GetMyOpenShiftHandler>();

        services.AddScoped<IVaultRepository, VaultRepository>();
        services.AddScoped<IVaultPolicyProvider, DefaultVaultPolicyProvider>();
        services.AddScoped<IVaultQuery, VaultQuery>();
        services.AddScoped<ICommandHandler<RequestVaultOperationCommand, Guid>, RequestVaultOperationHandler>();
        services.AddScoped<ICommandHandler<DecideVaultOperationCommand>, DecideVaultOperationHandler>();
        services.AddScoped<IQueryHandler<GetVaultStockQuery, VaultStock>, GetVaultStockHandler>();
        services.AddScoped<IQueryHandler<ListVaultOperationsQuery, VaultOperationPage>, ListVaultOperationsHandler>();

        services.AddScoped<IPlayerAccountRepository, PlayerAccountRepository>();
        services.AddScoped<IPlayerAccountPolicyProvider, DefaultPlayerAccountPolicyProvider>();
        services.AddScoped<IPlayerAccountQuery, PlayerAccountQuery>();
        services.AddScoped<PlayerAccountOperation>();
        services.AddScoped<BuyInHandler>();
        services.AddScoped<CashOutHandler>();
        services.AddScoped<ExchangePlaqueHandler>();
        services.AddScoped<RecordHandHandler>();
        services.AddScoped<ICommandHandler<RequestDiscountCommand, Guid>, RequestDiscountHandler>();
        services.AddScoped<ICommandHandler<DecideDiscountCommand>, DecideDiscountHandler>();
        services.AddScoped<IQueryHandler<GetPlayerAccountQuery, PlayerAccountView>, GetPlayerAccountHandler>();
        services.AddScoped<IQueryHandler<ListAccountTransactionsQuery, AccountTransactionPage>, ListAccountTransactionsHandler>();
        services.AddScoped<IQueryHandler<GetReconciliationQuery, AccountReconciliation>, GetReconciliationHandler>();
        return services;
    }

    public static Task MigrateFinanceDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<FinanceDbContext>().Database.MigrateAsync(ct);
    }
}
