using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Application.Casino;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Settings;
using Sgt.Modules.Hotel.Application.Setup;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Hotel.Infrastructure.Persistence;

namespace Sgt.Modules.Hotel.Infrastructure;

/// <summary>Otel (S Vista) kayıtları. Host, <see cref="IPersonalDataProtector"/> kaydını ayrıca yapar (ADR-0005).</summary>
public static class HotelInfrastructureModule
{
    public static IServiceCollection AddHotelModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<HotelDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", HotelDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<HotelDbContext>("Hotel");
        services.AddIntegrationEventType<HotelChangedV1>();
        services.AddIntegrationEventType<HotelReservationChangedV1>();
        services.AddIntegrationEventType<HotelFolioChangedV1>();
        services.AddIntegrationEventType<HotelPaymentReceivedV1>();
        services.AddIntegrationEventType<HotelPaymentRefundedV1>();
        services.AddIntegrationEventType<FbRoomChargeRejectedV1>();

        services.AddScoped<TrackedHotel>();
        services.AddScoped<IRoomTypeRepository, RoomTypeRepository>();
        services.AddScoped<IRoomRepository, RoomRepository>();
        services.AddScoped<IGuestRepository, GuestRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IHotelUnitOfWork, HotelUnitOfWork>();
        services.AddScoped<AvailabilityGuard>();
        services.AddScoped<IFolioRepository, FolioRepository>();
        services.AddScoped<ITaxSettingsRepository, TaxSettingsRepository>();
        services.AddScoped<IRoomCompGuard, RoomCompGuard>();
        services.AddScoped<CompPaymentAuthorizer>();
        services.AddScoped<IRoomCompRepository, RoomCompRepository>();
        services.AddScoped<IUnmatchedChargeRepository, UnmatchedChargeRepository>();
        services.AddScoped<IHotelInbox, HotelInbox>();
        services.AddScoped<IHotelStayQuery, HotelStayQuery>();
        services.AddIntegrationEventType<DirectCompChangedV1>();
        services.AddIntegrationEventType<FbRoomChargeRequestedV1>();
        services.AddScoped<IIntegrationEventHandler<DirectCompChangedV1>, RoomCompGrantedConsumer>();
        services.AddScoped<IIntegrationEventHandler<FbRoomChargeRequestedV1>, FbRoomChargeConsumer>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<IServiceResourceRepository, ServiceResourceRepository>();
        services.AddScoped<IServiceBookingRepository, ServiceBookingRepository>();
        services.AddScoped<FolioAccess>();
        services.AddScoped<CurrencyConverter>();

        services.AddScoped<ICommandHandler<DefineRoomTypeCommand, Guid>, DefineRoomTypeHandler>();
        services.AddScoped<IQueryHandler<ListRoomTypesQuery, IReadOnlyList<RoomTypeView>>, ListRoomTypesHandler>();
        services.AddScoped<ICommandHandler<DefineRoomCommand, Guid>, DefineRoomHandler>();
        services.AddScoped<IQueryHandler<ListRoomsQuery, IReadOnlyList<RoomView>>, ListRoomsHandler>();

        services.AddScoped<ICommandHandler<RegisterGuestCommand, Guid>, RegisterGuestHandler>();
        services.AddScoped<IQueryHandler<SearchGuestsQuery, Result<GuestPage>>, SearchGuestsHandler>();
        services.AddScoped<IQueryHandler<GetGuestQuery, GuestView?>, GetGuestHandler>();

        services.AddScoped<ICommandHandler<CreateReservationCommand, Guid>, CreateReservationHandler>();
        services.AddScoped<ICommandHandler<DecideReservationCommand>, DecideReservationHandler>();
        services.AddScoped<ICommandHandler<CancelReservationCommand>, CancelReservationHandler>();
        services.AddScoped<ICommandHandler<NoShowReservationCommand>, NoShowReservationHandler>();
        services.AddScoped<ICommandHandler<AssignGuestCommand>, AssignGuestHandler>();
        services.AddScoped<ICommandHandler<CheckInCommand>, CheckInHandler>();
        services.AddScoped<IQueryHandler<GetReservationQuery, ReservationView?>, GetReservationHandler>();
        services.AddScoped<IQueryHandler<ListReservationsQuery, Result<ReservationPage>>, ListReservationsHandler>();
        services.AddScoped<IQueryHandler<AvailabilityQuery, Result<AvailabilityView>>, AvailabilityHandler>();

        services.AddScoped<ICommandHandler<PostChargeCommand, Guid>, PostChargeHandler>();
        services.AddScoped<ICommandHandler<PostNightsCommand, int>, PostNightsHandler>();
        services.AddScoped<ICommandHandler<TakePaymentCommand, PaymentResult>, TakePaymentHandler>();
        services.AddScoped<ICommandHandler<RequestReversalCommand, Guid>, RequestReversalHandler>();
        services.AddScoped<ICommandHandler<DecideReversalCommand>, DecideReversalHandler>();
        services.AddScoped<ICommandHandler<CheckOutCommand>, CheckOutHandler>();
        services.AddScoped<IQueryHandler<GetFolioQuery, FolioView?>, GetFolioHandler>();
        services.AddScoped<ICommandHandler<ProposeTaxRateCommand, Guid>, ProposeTaxRateHandler>();
        services.AddScoped<ICommandHandler<DecideTaxRateCommand>, DecideTaxRateHandler>();
        services.AddScoped<IGuestAnonymizationRepository, GuestAnonymizationRepository>();
        services.AddScoped<ICommandHandler<RequestGuestAnonymizationCommand, Guid>, RequestGuestAnonymizationHandler>();
        services.AddScoped<ICommandHandler<DecideGuestAnonymizationCommand>, DecideGuestAnonymizationHandler>();
        services.AddScoped<IQueryHandler<ListGuestAnonymizationsQuery, IReadOnlyList<GuestAnonymizationView>>, ListGuestAnonymizationsHandler>();
        services.AddScoped<IQueryHandler<GetTaxSettingsQuery, Result<TaxSettingsView>>, GetTaxSettingsHandler>();
        services.AddScoped<ICommandHandler<LinkGuestPlayerCommand>, LinkGuestPlayerHandler>();
        services.AddScoped<ICommandHandler<RequestCasinoReservationCommand, Guid>, RequestCasinoReservationHandler>();
        services.AddScoped<ICommandHandler<AssignUnmatchedCommand>, AssignUnmatchedHandler>();
        services.AddScoped<ICommandHandler<RejectUnmatchedCommand>, RejectUnmatchedHandler>();
        services.AddScoped<IQueryHandler<ListUnmatchedQuery, UnmatchedChargePage>, ListUnmatchedHandler>();
        services.AddScoped<ICommandHandler<HousekeepingCommand>, HousekeepingHandler>();
        services.AddScoped<ICommandHandler<CreateMaintenanceCommand, Guid>, CreateMaintenanceHandler>();
        services.AddScoped<ICommandHandler<UpdateMaintenanceCommand>, UpdateMaintenanceHandler>();
        services.AddScoped<IQueryHandler<ListMaintenanceQuery, MaintenancePage>, ListMaintenanceHandler>();
        services.AddScoped<ICommandHandler<DefineServiceResourceCommand, Guid>, DefineServiceResourceHandler>();
        services.AddScoped<IQueryHandler<ListServiceResourcesQuery, IReadOnlyList<ServiceResourceView>>, ListServiceResourcesHandler>();
        services.AddScoped<ICommandHandler<BookServiceCommand, Guid>, BookServiceHandler>();
        services.AddScoped<ICommandHandler<BookingTransitionCommand>, BookingTransitionHandler>();
        services.AddScoped<IQueryHandler<ListServiceBookingsQuery, Result<ServiceBookingPage>>, ListServiceBookingsHandler>();
        return services;
    }

    public static Task MigrateHotelDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<HotelDbContext>().Database.MigrateAsync(ct);
    }
}
