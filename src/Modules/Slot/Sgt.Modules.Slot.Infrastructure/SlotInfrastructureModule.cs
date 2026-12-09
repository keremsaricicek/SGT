using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Slot.Application.Alerts;
using Sgt.Modules.Slot.Application.Corrections;
using Sgt.Modules.Slot.Application.Counts;
using Sgt.Modules.Slot.Application.Handpays;
using Sgt.Modules.Slot.Application.Tito;
using Sgt.Modules.Slot.Application.Integration;
using Sgt.Modules.Slot.Application.Sessions;
using Sgt.Modules.Slot.Domain;
using Sgt.Modules.Slot.Infrastructure.Integration;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Slot.Application.Incidents;
using Sgt.Modules.Slot.Application.Progressive;
using Sgt.Modules.Slot.Application.Machines;
using Sgt.Modules.Slot.Application.Meters;
using Sgt.Modules.Slot.Application.Performance;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Infrastructure.Persistence;

namespace Sgt.Modules.Slot.Infrastructure;

public static class SlotInfrastructureModule
{
    public static IServiceCollection AddSlotModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<SlotDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", SlotDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<SlotDbContext>("Slot");
        services.AddIntegrationEventType<SlotChangedV1>();
        services.AddIntegrationEventType<SlotMetersReportedV1>();

        services.AddScoped<ISlotMachineRepository, SlotMachineRepository>();
        services.AddScoped<IMeterLedger, MeterLedger>();
        services.AddScoped<IIncidentRepository, IncidentRepository>();
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<IStateCorrectionRepository, StateCorrectionRepository>();
        services.AddScoped<ISlotOutbox, SlotOutbox>();
        services.AddScoped<ISlotUnitOfWork, SlotUnitOfWork>();
        services.AddScoped<MeterAlertRaiser>();
        services.AddScoped<MeterRecorder>();
        services.AddScoped<CorrectionGuard>();

        services.AddScoped<ICommandHandler<DefineMachineCommand, Guid>, DefineMachineHandler>();
        services.AddScoped<ICommandHandler<EnterReadingCommand>, EnterReadingHandler>();
        services.AddScoped<ICommandHandler<IngestDeviceReadingCommand>, IngestDeviceReadingHandler>();
        services.AddScoped<ICommandHandler<ImportReadingsCommand, ImportReport>, ImportReadingsHandler>();
        services.AddScoped<ICommandHandler<RecordAdjustmentCommand>, RecordAdjustmentHandler>();
        services.AddScoped<ICommandHandler<OpenIncidentCommand, Guid>, OpenIncidentHandler>();
        services.AddScoped<ICommandHandler<CloseIncidentCommand>, CloseIncidentHandler>();
        services.AddScoped<ICommandHandler<AcknowledgeAlertCommand>, AcknowledgeAlertHandler>();
        services.AddScoped<ICommandHandler<RequestStateCorrectionCommand, Guid>, RequestStateCorrectionHandler>();
        services.AddScoped<ICommandHandler<DecideStateCorrectionCommand>, DecideStateCorrectionHandler>();
        services.AddScoped<IQueryHandler<ListStateCorrectionsQuery, IReadOnlyList<StateCorrectionView>>, ListStateCorrectionsHandler>();
        services.AddScoped<IQueryHandler<ListMachinesQuery, IReadOnlyList<MachineSummary>>, ListMachinesHandler>();
        services.AddScoped<IQueryHandler<GetMachineQuery, MachineDetail?>, GetMachineHandler>();
        services.AddScoped<IQueryHandler<GetPerformanceQuery, Result<PerformanceReport>>, GetPerformanceHandler>();
        services.AddScoped<IQueryHandler<ListIncidentsQuery, IReadOnlyList<IncidentView>>, ListIncidentsHandler>();
        services.AddScoped<IQueryHandler<ListAlertsQuery, IReadOnlyList<AlertView>>, ListAlertsHandler>();

        services.AddIntegrationEventType<ProgressiveJackpotHitV1>();
        services.AddScoped<IProgressiveRepository, ProgressiveRepository>();
        services.AddScoped<ICommandHandler<DefineProgressiveCommand, Guid>, DefineProgressiveHandler>();
        services.AddScoped<ICommandHandler<SetProgressiveActiveCommand>, SetProgressiveActiveHandler>();
        services.AddScoped<ICommandHandler<ContributeProgressiveCommand, ContributionResult>, ContributeProgressiveHandler>();
        services.AddScoped<ICommandHandler<RequestProgressiveHitCommand, Guid>, RequestProgressiveHitHandler>();
        services.AddScoped<ICommandHandler<DecideProgressiveHitCommand>, DecideProgressiveHitHandler>();
        services.AddScoped<IQueryHandler<ListProgressivesQuery, IReadOnlyList<ProgressiveView>>, ListProgressivesHandler>();
        services.AddScoped<IQueryHandler<ListProgressiveHitsQuery, IReadOnlyList<ProgressiveHitView>>, ListProgressiveHitsHandler>();
        services.AddScoped<IQueryHandler<ProgressiveMovementsQuery, IReadOnlyList<ProgressiveMovementView>>, ProgressiveMovementsHandler>();

        services.AddIntegrationEventType<HandpayApprovedV1>();
        services.AddIntegrationEventType<SlotDropCountedV1>();
        services.AddIntegrationEventType<SlotSessionEndedV1>();
        services.AddIntegrationEventType<StaffPayoutChangedV1>();
        services.AddIntegrationEventType<TitoRedemptionRequestedV1>();
        services.AddScoped<ITitoRepository, TitoRepository>();
        services.AddScoped<ICommandHandler<IssueTitoCommand, Guid>, IssueTitoHandler>();
        services.AddScoped<ICommandHandler<RedeemTitoCommand, TitoRedemption>, RedeemTitoHandler>();
        services.AddScoped<ICommandHandler<DecideTitoRedeemCommand>, DecideTitoRedeemHandler>();
        services.AddScoped<ICommandHandler<RedeemTitoAtMachineCommand>, RedeemTitoAtMachineHandler>();
        services.AddScoped<ICommandHandler<RequestTitoVoidCommand>, RequestTitoVoidHandler>();
        services.AddScoped<ICommandHandler<DecideTitoVoidCommand>, DecideTitoVoidHandler>();
        services.AddScoped<ICommandHandler<ExpireTitoCommand, ExpireTitoReport>, ExpireTitoHandler>();
        services.AddScoped<IQueryHandler<ListTitoQuery, IReadOnlyList<TitoView>>, ListTitoHandler>();
        services.AddScoped<IQueryHandler<TitoReconciliationQuery, Result<IReadOnlyList<TitoReconciliationLine>>>, TitoReconciliationHandler>();
        services.AddScoped<IIntegrationEventHandler<StaffPayoutChangedV1>, TitoPaidConsumer>();
        services.AddScoped<IHandpayRepository, HandpayRepository>();
        services.AddScoped<IDropCountRepository, DropCountRepository>();
        services.AddScoped<ISlotSessionRepository, SlotSessionRepository>();
        services.AddScoped<IVendorMapRepository, VendorMapRepository>();
        services.AddScoped<ISourceIngestLog, SourceIngestLog>();
        services.AddScoped<ISlotInbox, SlotInbox>();
        services.AddSingleton<ISlotDataSourceFactory, SlotDataSourceFactory>();
        services.AddScoped<ICommandHandler<RecordHandpayCommand, Guid>, RecordHandpayHandler>();
        services.AddScoped<ICommandHandler<DecideHandpayCommand>, DecideHandpayHandler>();
        services.AddScoped<IQueryHandler<ListHandpaysQuery, IReadOnlyList<HandpayView>>, ListHandpaysHandler>();
        services.AddScoped<IIntegrationEventHandler<StaffPayoutChangedV1>, HandpayPaidConsumer>();
        services.AddScoped<ICommandHandler<RecordDropCountCommand, Guid>, RecordDropCountHandler>();
        services.AddScoped<ICommandHandler<RequestDropReversalCommand, Guid>, RequestDropReversalHandler>();
        services.AddScoped<ICommandHandler<DecideDropReversalCommand>, DecideDropReversalHandler>();
        services.AddScoped<IQueryHandler<ListDropCountsQuery, IReadOnlyList<DropCountView>>, ListDropCountsHandler>();
        services.AddScoped<IQueryHandler<ListDropReversalsQuery, IReadOnlyList<DropReversalView>>, ListDropReversalsHandler>();
        services.AddScoped<ICommandHandler<CardInCommand, Guid>, CardInHandler>();
        services.AddScoped<ICommandHandler<CardOutCommand>, CardOutHandler>();
        services.AddScoped<IQueryHandler<ListSessionsQuery, IReadOnlyList<SlotSessionView>>, ListSessionsHandler>();
        services.AddScoped<ICommandHandler<DefineVendorMappingCommand>, DefineVendorMappingHandler>();
        services.AddScoped<IQueryHandler<ListVendorMappingsQuery, IReadOnlyList<VendorMappingView>>, ListVendorMappingsHandler>();
        services.AddScoped<ICommandHandler<IngestFeedCommand, IngestReport>, IngestFeedHandler>();
        services.AddPendingApprovalSource();
        return services;
    }

    public static Task MigrateSlotDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<SlotDbContext>().Database.MigrateAsync(ct);
    }
}
