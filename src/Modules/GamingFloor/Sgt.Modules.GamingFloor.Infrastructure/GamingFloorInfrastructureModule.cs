using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.GamingFloor.Application.Devices;
using Sgt.Modules.GamingFloor.Application.Dealers;
using Sgt.Modules.GamingFloor.Application.Hands;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Application.Ratings;
using Sgt.Modules.GamingFloor.Application.Rfid;
using Sgt.Modules.GamingFloor.Application.Slots;
using Sgt.Modules.GamingFloor.Application.Tables;
using Sgt.Modules.GamingFloor.Application.Terminals;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.GamingFloor.Infrastructure.Devices;
using Sgt.Modules.GamingFloor.Infrastructure.Persistence;

namespace Sgt.Modules.GamingFloor.Infrastructure;

public static class GamingFloorInfrastructureModule
{
    public static IServiceCollection AddGamingFloorModule(this IServiceCollection services, string connectionString, int? deviceMaxFailures = null, int? deviceLockMinutes = null)
    {
        services.AddDbContext<FloorDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", FloorDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<FloorDbContext>("GamingFloor");
        services.AddIntegrationEventType<FloorChangedV1>();
        services.AddIntegrationEventType<PlayerRatedV1>();
        services.AddIntegrationEventType<PlayerChipsChangedV1>();
        services.AddIntegrationEventType<SlotMetersReportedV1>();

        services.AddScoped<TrackedFloor>();
        services.AddScoped<ITableRepository, TableRepository>();
        services.AddScoped<IRatingRepository, RatingRepository>();
        services.AddScoped<ITerminalRepository, TerminalRepository>();
        services.AddScoped<IFloorUnitOfWork, FloorUnitOfWork>();
        services.TryAddSingleton<UnconfiguredRfidDevice>();
        services.TryAddSingleton<IRfidReader>(p => p.GetRequiredService<UnconfiguredRfidDevice>());
        services.TryAddSingleton<IRfidWriter>(p => p.GetRequiredService<UnconfiguredRfidDevice>());
        services.TryAddScoped<IPlayerCardResolver, PlayerCardResolver>();
        services.TryAddSingleton(new DeviceLockoutOptions(deviceMaxFailures ?? 0, deviceLockMinutes is > 0 ? TimeSpan.FromMinutes(deviceLockMinutes.Value) : null));
        services.TryAddSingleton<DeviceFailureTracker>();
        services.AddScoped<IPlayerLocationQuery, PlayerLocationQuery>();
        services.AddScoped<IDailyFloorQuery, DailyFloorQuery>();
        services.AddScoped<IPlayerPlayQuery, PlayerPlayQuery>();
        services.AddScoped<ITableHourlyQuery, TableHourlyQuery>();
        services.AddScoped<ILiveFloorQuery, LiveFloorQuery>();
        services.AddScoped<ISlotMachineRepository, SlotMachineRepository>();
        services.AddScoped<IFloorEvents, FloorEvents>();
        services.AddScoped<IFloorInbox, FloorInbox>();
        services.AddScoped<MeterReadingRecorder>();

        services.AddScoped<Sgt.Modules.GamingFloor.Contracts.ITableDirectoryQuery, TableDirectoryQuery>();
        services.AddScoped<ICommandHandler<UpdateTableCommand>, UpdateTableHandler>();
        services.AddScoped<ICommandHandler<SetTableActiveCommand>, SetTableActiveHandler>();
        services.AddScoped<IQueryHandler<GetTableWinQuery, IReadOnlyList<TableWinView>>, GetTableWinHandler>();
        services.AddScoped<ICommandHandler<DefineTableCommand, Guid>, DefineTableHandler>();
        services.AddScoped<OpenTableSessionHandler>();
        services.AddScoped<CloseTableSessionHandler>();
        services.AddScoped<StartRatingHandler>();
        services.AddScoped<ICommandHandler<StartRatingCommand, Guid>, DeviceGatedStartRatingHandler>();
        services.AddScoped<ICommandHandler<FinishRatingCommand>, FinishRatingHandler>();
        services.AddScoped<ICommandHandler<CorrectRatingCommand>, CorrectRatingHandler>();
        services.AddScoped<IQueryHandler<ListRunningRatingsQuery, IReadOnlyList<RunningRatingView>>, ListRunningRatingsHandler>();
        services.AddScoped<IQueryHandler<ListTablesQuery, IReadOnlyList<TableView>>, ListTablesHandler>();
        services.AddScoped<ICommandHandler<RegisterTerminalCommand, TerminalRegistration>, RegisterTerminalHandler>();
        services.AddScoped<ICommandHandler<RevokeTerminalCommand>, RevokeTerminalHandler>();
        services.AddScoped<ICommandHandler<RotateTerminalKeyCommand, TerminalRegistration>, RotateTerminalKeyHandler>();
        services.AddScoped<DeviceGate>();
        services.AddScoped<IQueryHandler<ListTerminalsQuery, IReadOnlyList<TerminalView>>, ListTerminalsHandler>();
        services.AddScoped<ICommandHandler<RecordHandCommand, HandRecordedView>, RecordHandHandler>();
        services.AddScoped<ICommandHandler<RecordChipAdjustmentCommand, HandRecordedView>, RecordChipAdjustmentHandler>();
        services.AddScoped<ICommandHandler<FinishRatingFromHandsCommand>, FinishRatingFromHandsHandler>();
        services.AddScoped<ICommandHandler<SeatPlayerByCardCommand, Guid>, SeatPlayerByCardHandler>();
        services.AddScoped<IQueryHandler<GetTableChipsQuery, TableChipsView?>, GetTableChipsHandler>();
        services.AddScoped<ICommandHandler<DefineSlotMachineCommand, Guid>, DefineSlotMachineHandler>();
        services.AddScoped<ICommandHandler<EnterMeterReadingCommand>, EnterMeterReadingHandler>();
        services.AddScoped<ICommandHandler<ImportMeterReadingsCommand, ImportReport>, ImportMeterReadingsHandler>();
        services.AddScoped<IQueryHandler<GetSlotFloorQuery, IReadOnlyList<SlotFloorRow>>, GetSlotFloorHandler>();
        services.AddScoped<IQueryHandler<GetSlotMachineQuery, SlotMachineView?>, GetSlotMachineHandler>();
        services.AddScoped<IIntegrationEventHandler<SlotMetersReportedV1>, SlotMetersReportedHandler>();
        services.AddScoped<IDealerAssignmentRepository, DealerAssignmentRepository>();
        services.AddScoped<ICommandHandler<AssignDealerCommand, Guid>, AssignDealerHandler>();
        services.AddScoped<ICommandHandler<EndDealerAssignmentCommand>, EndDealerAssignmentHandler>();
        services.AddScoped<IQueryHandler<ListDealerAssignmentsQuery, IReadOnlyList<DealerAssignmentView>>, ListDealerAssignmentsHandler>();
        services.AddScoped<IQueryHandler<ListFloorLocationsQuery, IReadOnlyList<FloorLocationView>>, ListFloorLocationsHandler>();
        return services;
    }

    public static Task MigrateGamingFloorDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<FloorDbContext>().Database.MigrateAsync(ct);
    }
}
