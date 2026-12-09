using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.CashComps;
using Sgt.Modules.Finance.Application.FbCash;
using Sgt.Modules.Finance.Application.HotelCash;
using Sgt.Modules.Finance.Application.PromoCash;
using Sgt.Modules.Finance.Application.TableOps;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Finance.Application.Crypto;
using Sgt.Modules.Finance.Application.Markers;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Settings;
using Sgt.Modules.Finance.Application.Treasury;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Finance.Infrastructure.Persistence;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Loyalty.Contracts;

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
        services.AddScoped<IPlayerAccountReportQuery, PlayerAccountReportQuery>();
        services.AddScoped<ICashTransactionQuery, CashTransactionQuery>();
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
        services.AddScoped<IShiftListQuery, ShiftListQuery>();
        services.AddScoped<IQueryHandler<ListShiftsQuery, Result<ShiftListPage>>, ListShiftsHandler>();

        services.AddScoped<IVaultRepository, VaultRepository>();
        services.AddScoped<IVaultPolicyProvider, StoredVaultPolicyProvider>();
        services.AddScoped<IVaultQuery, VaultQuery>();
        services.AddScoped<ICommandHandler<RequestVaultOperationCommand, Guid>, RequestVaultOperationHandler>();
        services.AddScoped<ICommandHandler<DecideVaultOperationCommand>, DecideVaultOperationHandler>();
        services.AddScoped<IQueryHandler<GetVaultStockQuery, VaultStock>, GetVaultStockHandler>();
        services.AddScoped<IQueryHandler<GetVaultConsistencyQuery, VaultConsistency>, GetVaultConsistencyHandler>();
        services.AddScoped<IQueryHandler<ListVaultOperationsQuery, VaultOperationPage>, ListVaultOperationsHandler>();

        services.AddScoped<IPlayerAccountRepository, PlayerAccountRepository>();
        services.AddScoped<IPlayerAccountPolicyProvider, StoredPlayerAccountPolicyProvider>();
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

        services.AddScoped<AccountSession>();
        services.AddScoped<IMarkerRepository, MarkerRepository>();
        services.AddScoped<IMarkerPolicyProvider, StoredMarkerPolicyProvider>();
        services.AddScoped<IMarkerQuery, MarkerQuery>();
        services.AddScoped<IMarkerExposureQuery, MarkerExposureQuery>();
        services.AddScoped<ICommandHandler<RequestMarkerCommand, Guid>, RequestMarkerHandler>();
        services.AddScoped<ICommandHandler<DecideMarkerCommand>, DecideMarkerHandler>();
        services.AddScoped<ICommandHandler<RepayMarkerCommand, MarkerRepaymentResult>, RepayMarkerHandler>();
        services.AddScoped<IQueryHandler<ListMarkersQuery, MarkerPage>, ListMarkersHandler>();

        services.AddScoped<TryValuation>();
        services.AddScoped<ICryptoPurchaseRepository, CryptoPurchaseRepository>();
        services.AddScoped<ICryptoPolicyProvider, StoredCryptoPolicyProvider>();
        services.AddScoped<ICryptoPurchaseQuery, CryptoPurchaseQuery>();
        services.AddScoped<ICommandHandler<RequestCryptoPurchaseCommand, Guid>, RequestCryptoPurchaseHandler>();
        services.AddScoped<ICommandHandler<DecideCryptoPurchaseCommand>, DecideCryptoPurchaseHandler>();
        services.AddScoped<IQueryHandler<ListCryptoPurchasesQuery, CryptoPurchasePage>, ListCryptoPurchasesHandler>();
        services.AddScoped<ICashCompPayoutRepository, CashCompPayoutRepository>();
        services.AddScoped<ICompPayoutPolicyProvider, StoredCompPayoutPolicyProvider>();
        services.AddScoped<StoredPolicies>();
        services.AddScoped<IFacilitySettingRepository, FacilitySettingRepository>();
        services.AddScoped<IFacilitySettingQuery, FacilitySettingQuery>();
        services.AddScoped<ICommandHandler<ProposeSettingCommand, Guid>, ProposeSettingHandler>();
        services.AddScoped<ICommandHandler<DecideSettingCommand>, DecideSettingHandler>();
        services.AddScoped<IQueryHandler<GetFacilitySettingsQuery, FacilitySettings>, GetFacilitySettingsHandler>();
        services.AddScoped<IQueryHandler<ListSettingProposalsQuery, SettingProposalPage>, ListSettingProposalsHandler>();
        services.AddIntegrationEventType<FacilitySettingChangedV1>();
        services.AddScoped<IRejectedHandRepository, RejectedHandRepository>();
        services.AddScoped<IRejectedHandQuery, RejectedHandQuery>();
        services.AddScoped<IQueryHandler<ListRejectedHandsQuery, RejectedHandPage>, ListRejectedHandsHandler>();
        services.AddScoped<ICommandHandler<ReapplyHandResultCommand>, ReapplyHandResultHandler>();
        services.AddIntegrationEventType<HandResultReappliedV1>();
        services.AddScoped<IIntegrationEventHandler<PlayerChipsChangedV1>, HandResultConsumer>();
        services.AddScoped<RequestChipAdjustmentHandler>();
        services.AddScoped<ICommandHandler<DecideChipAdjustmentCommand>, DecideChipAdjustmentHandler>();
        services.AddScoped<IIntegrationEventHandler<PlayerChipsChangedV1>, ChipAdjustmentConsumer>();
        services.AddIntegrationEventType<PlayerChipsChangedV1>();
        services.AddIntegrationEventType<HandResultRejectedV1>();
        services.AddScoped<ICashCompPayoutQuery, CashCompPayoutQuery>();
        services.AddScoped<CompPayoutGate>();
        services.AddScoped<ICommandHandler<PayCashCompCommand, CashCompPayoutResult>, PayCashCompHandler>();
        services.AddScoped<ICommandHandler<DecideCashCompPayoutCommand>, DecideCashCompPayoutHandler>();
        services.AddScoped<IQueryHandler<ListCashCompPayoutsQuery, CashCompPayoutPage>, ListCashCompPayoutsHandler>();
        services.AddScoped<IFbCashReceiptRepository, FbCashReceiptRepository>();
        services.AddScoped<IFbCashReceiptQuery, FbCashReceiptQuery>();
        services.AddScoped<ICommandHandler<ApplyFbCashCommand>, ApplyFbCashHandler>();
        services.AddScoped<IQueryHandler<ListFbCashReceiptsQuery, FbCashReceiptPage>, ListFbCashReceiptsHandler>();
        services.AddScoped<IIntegrationEventHandler<FbCashReceivedV1>, FbCashReceivedConsumer>();
        services.AddIntegrationEventType<FbCashReceivedV1>();
        services.AddIntegrationEventType<FbCashReceiptChangedV1>();
        services.AddScoped<IFinanceInbox, FinanceInbox>();
        services.AddScoped<IStaffPayoutRepository, StaffPayoutRepository>();
        services.AddScoped<IStaffPayoutQuery, StaffPayoutQuery>();
        services.AddScoped<StaffPayoutRecorder>();
        services.AddScoped<ICommandHandler<ApplyStaffPayoutCommand>, ApplyStaffPayoutHandler>();
        services.AddScoped<IQueryHandler<ListStaffPayoutsQuery, StaffPayoutPage>, ListStaffPayoutsHandler>();
        services.AddScoped<IIntegrationEventHandler<PayrollPaidV1>, PayrollPaidConsumer>();
        services.AddScoped<IIntegrationEventHandler<StaffAdvanceApprovedV1>, StaffAdvanceApprovedConsumer>();
        services.AddScoped<IIntegrationEventHandler<Sgt.Modules.Slot.Contracts.HandpayApprovedV1>, HandpayApprovedConsumer>();
        services.AddIntegrationEventType<Sgt.Modules.Slot.Contracts.HandpayApprovedV1>();
        services.AddScoped<IIntegrationEventHandler<Sgt.Modules.Slot.Contracts.TitoRedemptionRequestedV1>, TitoRedemptionRequestedConsumer>();
        services.AddIntegrationEventType<Sgt.Modules.Slot.Contracts.TitoRedemptionRequestedV1>();
        services.AddIntegrationEventType<PayrollPaidV1>();
        services.AddIntegrationEventType<StaffAdvanceApprovedV1>();
        services.AddIntegrationEventType<StaffPayoutChangedV1>();
        services.AddScoped<ITableLookup, TableLookup>();
        services.AddScoped<IDropSessionRepository, DropSessionRepository>();
        services.AddScoped<ITableOpsQuery, TableOpsQuery>();
        services.AddScoped<ITableFlowQuery, TableFlowQuery>();
        services.AddScoped<ICommandHandler<RequestTableMovementCommand, Guid>, RequestTableMovementHandler>();
        services.AddScoped<ICommandHandler<DecideTableOperationCommand>, DecideTableOperationHandler>();
        services.AddScoped<ICommandHandler<OpenDropSessionCommand, Guid>, OpenDropSessionHandler>();
        services.AddScoped<ICommandHandler<CloseDropSessionCommand>, CloseDropSessionHandler>();
        services.AddScoped<ICommandHandler<RequestDropCountCommand, Guid>, RequestDropCountHandler>();
        services.AddScoped<ICommandHandler<RequestDropCorrectionCommand, Guid>, RequestDropCorrectionHandler>();
        services.AddScoped<IQueryHandler<ListTableOperationsQuery, TableOperationPage>, ListTableOperationsHandler>();
        services.AddScoped<IQueryHandler<GetTableStockQuery, TableStockResult>, GetTableStockHandler>();
        services.AddScoped<IQueryHandler<ListDropSessionsQuery, DropSessionPage>, ListDropSessionsHandler>();
        services.AddIntegrationEventType<DropCountSessionChangedV1>();
        services.AddScoped<IHotelCashRepository, HotelCashRepository>();
        services.AddScoped<IHotelCashQuery, HotelCashQuery>();
        services.AddScoped<HotelCashRecorder>();
        services.AddScoped<ICommandHandler<ApplyHotelCashCommand>, ApplyHotelCashHandler>();
        services.AddScoped<IQueryHandler<ListHotelCashQuery, HotelCashPage>, ListHotelCashHandler>();
        services.AddScoped<IIntegrationEventHandler<HotelPaymentReceivedV1>, HotelPaymentReceivedCashConsumer>();
        services.AddScoped<IIntegrationEventHandler<HotelPaymentRefundedV1>, HotelPaymentRefundedCashConsumer>();
        services.AddIntegrationEventType<HotelPaymentReceivedV1>();
        services.AddIntegrationEventType<HotelPaymentRefundedV1>();
        services.AddIntegrationEventType<HotelCashMovementChangedV1>();
        services.AddScoped<IPromoCashRepository, PromoCashRepository>();
        services.AddScoped<IPromoCashQuery, PromoCashQuery>();
        services.AddScoped<PromoCashRecorder>();
        services.AddScoped<ICommandHandler<ApplyPromoCashCommand>, ApplyPromoCashHandler>();
        services.AddScoped<IQueryHandler<ListPromoCashQuery, PromoCashPage>, ListPromoCashHandler>();
        services.AddScoped<IIntegrationEventHandler<TournamentEntryFeeCollectedV1>, TournamentEntryFeeCollectedCashConsumer>();
        services.AddScoped<IIntegrationEventHandler<TournamentEntryFeeRefundedV1>, TournamentEntryFeeRefundedCashConsumer>();
        services.AddScoped<IIntegrationEventHandler<TournamentPrizeAwardedV1>, TournamentPrizeAwardedCashConsumer>();
        services.AddScoped<IIntegrationEventHandler<FreePlayRedeemedV1>, FreePlayRedeemedCostConsumer>();
        services.AddIntegrationEventType<TournamentEntryFeeCollectedV1>();
        services.AddIntegrationEventType<TournamentEntryFeeRefundedV1>();
        services.AddIntegrationEventType<TournamentPrizeAwardedV1>();
        services.AddIntegrationEventType<FreePlayRedeemedV1>();
        services.AddIntegrationEventType<PromoCashMovementChangedV1>();
        services.AddScoped<IIntegrationEventHandler<CashCompGrantedV1>, CashCompGrantedHandler>();
        services.AddIntegrationEventType<CashCompGrantedV1>();
        services.AddIntegrationEventType<MarkerChangedV1>();
        services.AddIntegrationEventType<CashCompPayoutChangedV1>();
        services.AddIntegrationEventType<CryptoPurchaseChangedV1>();
        services.AddPendingApprovalSource();
        return services;
    }

    public static Task MigrateFinanceDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<FinanceDbContext>().Database.MigrateAsync(ct);
    }
}
