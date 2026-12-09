using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Application.Billing;
using Sgt.Modules.Hotel.Application.Casino;
using Sgt.Modules.Hotel.Application.CityLedger;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Hotel.Infrastructure.Adapters;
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
        services.AddPendingApprovalSource();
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
        services.AddIntegrationEventType<HotelCityLedgerChangedV1>();
        services.AddIntegrationEventType<HotelInvoiceIssuedV1>();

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
        services.AddScoped<StayPricer>();
        services.AddScoped<IRatePlanRepository, RatePlanRepository>();
        services.AddScoped<INightAuditRepository, NightAuditRepository>();
        services.AddScoped<INightAuditScheduleRepository, NightAuditScheduleRepository>();
        services.AddScoped<ScheduledNightAuditRunner>();
        services.AddHostedService<NightAuditSchedulerService>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IInvoiceNumbering, InvoiceNumbering>();
        services.AddScoped<ICityLedgerRepository, CityLedgerRepository>();
        services.AddScoped<CurrencyConverter>();

        services.AddScoped<ICommandHandler<DefineRoomTypeCommand, Guid>, DefineRoomTypeHandler>();
        services.AddScoped<IQueryHandler<ListRoomTypesQuery, IReadOnlyList<RoomTypeView>>, ListRoomTypesHandler>();
        services.AddScoped<ICommandHandler<DefineRoomCommand, Guid>, DefineRoomHandler>();
        services.AddScoped<IQueryHandler<ListRoomsQuery, IReadOnlyList<RoomView>>, ListRoomsHandler>();

        services.AddScoped<ICommandHandler<RegisterGuestCommand, Guid>, RegisterGuestHandler>();
        services.AddScoped<IQueryHandler<SearchGuestsQuery, Result<GuestPage>>, SearchGuestsHandler>();
        services.AddScoped<IQueryHandler<GetGuestQuery, GuestView?>, GetGuestHandler>();
        services.AddScoped<ICommandHandler<UpdateGuestProfileCommand>, UpdateGuestProfileHandler>();
        services.AddScoped<IQueryHandler<GetGuestProfileQuery, GuestProfileView?>, GetGuestProfileHandler>();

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

        services.AddScoped<ICommandHandler<UpdateRoomTypeCommand>, UpdateRoomTypeHandler>();
        services.AddScoped<ICommandHandler<SetRoomTypeActiveCommand>, SetRoomTypeActiveHandler>();
        services.AddScoped<ICommandHandler<UpdateRoomCommand>, UpdateRoomHandler>();
        services.AddScoped<ICommandHandler<SetRoomActiveCommand>, SetRoomActiveHandler>();
        services.AddScoped<ICommandHandler<DefineRatePlanCommand, Guid>, DefineRatePlanHandler>();
        services.AddScoped<ICommandHandler<AddRateSeasonCommand, Guid>, AddRateSeasonHandler>();
        services.AddScoped<ICommandHandler<SetRatePlanActiveCommand>, SetRatePlanActiveHandler>();
        services.AddScoped<IQueryHandler<ListRatePlansQuery, IReadOnlyList<RatePlanView>>, ListRatePlansHandler>();
        services.AddScoped<IQueryHandler<QuoteStayQuery, Result<StayQuoteView>>, QuoteStayHandler>();
        services.AddScoped<ICommandHandler<RunNightAuditCommand, NightAuditView>, RunNightAuditHandler>();
        services.AddScoped<IQueryHandler<ListNightAuditsQuery, IReadOnlyList<NightAuditView>>, ListNightAuditsHandler>();
        services.AddScoped<ICommandHandler<ConfigureNightAuditScheduleCommand>, ConfigureNightAuditScheduleHandler>();
        services.AddScoped<IQueryHandler<GetNightAuditScheduleQuery, NightAuditScheduleView>, GetNightAuditScheduleHandler>();
        services.AddScoped<ICommandHandler<IssueInvoiceCommand, IssuedInvoice>, IssueInvoiceHandler>();
        services.AddScoped<ICommandHandler<IssueReceiptCommand, IssuedInvoice>, IssueReceiptHandler>();
        services.AddScoped<IQueryHandler<GetInvoiceQuery, InvoiceView?>, GetInvoiceHandler>();
        services.AddScoped<IQueryHandler<ListInvoicesQuery, InvoicePage>, ListInvoicesHandler>();
        services.AddScoped<ICommandHandler<OpenSplitFolioCommand, Guid>, OpenSplitFolioHandler>();
        services.AddScoped<ICommandHandler<TransferChargeCommand>, TransferChargeHandler>();
        services.AddScoped<IQueryHandler<ListReservationFoliosQuery, IReadOnlyList<FolioSummaryView>>, ListReservationFoliosHandler>();
        services.AddScoped<ICommandHandler<DefineCityLedgerAccountCommand, Guid>, DefineCityLedgerAccountHandler>();
        services.AddScoped<ICommandHandler<TransferFolioToCityLedgerCommand, decimal>, TransferFolioToCityLedgerHandler>();
        services.AddScoped<ICommandHandler<SettleCityLedgerCommand, decimal>, SettleCityLedgerHandler>();
        services.AddScoped<IQueryHandler<ListCityLedgerQuery, IReadOnlyList<CityLedgerAccountView>>, ListCityLedgerHandler>();
        services.AddScoped<IQueryHandler<GetCityLedgerQuery, CityLedgerDetailView?>, GetCityLedgerHandler>();

        // Ön büro genişlemesi (Spec 068-074)
        services.AddScoped<IFrontOfficeRepository, FrontOfficeRepository>();
        services.AddScoped<IRoomKeyRepository, RoomKeyRepository>();
        services.AddScoped<IGroupBlockRepository, GroupBlockRepository>();
        services.AddScoped<IStayPackageRepository, StayPackageRepository>();
        services.AddScoped<IHousekeepingTaskRepository, HousekeepingTaskRepository>();
        services.AddScoped<IStayBoardQuery, StayBoardQuery>();
        services.AddScoped<IHotelReportQuery, HotelReportQuery>();
        services.AddSingleton<IDoorLockAdapter, SimulatedDoorLockAdapter>();
        services.AddScoped<StayKeyCanceller>();
        services.AddScoped<StayKeyReplacer>();
        services.AddScoped<PackageNightSupplier>();
        services.AddScoped<ICommandHandler<SetGuaranteeCommand>, SetGuaranteeHandler>();
        services.AddScoped<ICommandHandler<ModifyReservationCommand, Guid>, ModifyReservationHandler>();
        services.AddScoped<ICommandHandler<CreateMultiRoomCommand, IReadOnlyList<Guid>>, CreateMultiRoomHandler>();
        services.AddScoped<IQueryHandler<GetReservationLinksQuery, Result<ReservationExtrasView>>, GetReservationExtrasHandler>();
        services.AddScoped<ICommandHandler<WalkInCommand, Guid>, WalkInHandler>();
        services.AddScoped<ICommandHandler<MoveRoomCommand>, MoveRoomHandler>();
        services.AddScoped<ICommandHandler<PostDepartureFeeCommand, Guid>, PostDepartureFeeHandler>();
        services.AddScoped<ICommandHandler<IssueKeyCommand, Guid>, IssueKeyHandler>();
        services.AddScoped<ICommandHandler<CancelKeyCommand>, CancelKeyHandler>();
        services.AddScoped<IQueryHandler<ListKeysQuery, IReadOnlyList<RoomKeyView>>, ListKeysHandler>();
        services.AddScoped<ICommandHandler<DefineGroupBlockCommand, Guid>, DefineGroupBlockHandler>();
        services.AddScoped<ICommandHandler<PickupBlockRoomCommand, Guid>, PickupBlockRoomHandler>();
        services.AddScoped<ICommandHandler<TransferToGroupMasterCommand>, TransferToGroupMasterHandler>();
        services.AddScoped<ICommandHandler<TakeGroupPaymentCommand, Guid>, TakeGroupPaymentHandler>();
        services.AddScoped<ICommandHandler<CloseGroupBlockCommand>, CloseGroupBlockHandler>();
        services.AddScoped<IQueryHandler<ListGroupBlocksQuery, IReadOnlyList<GroupBlockView>>, ListGroupBlocksHandler>();
        services.AddScoped<ICommandHandler<DefinePackageCommand, Guid>, DefinePackageHandler>();
        services.AddScoped<ICommandHandler<DeactivatePackageCommand>, DeactivatePackageHandler>();
        services.AddScoped<IQueryHandler<ListPackagesQuery, IReadOnlyList<PackageView>>, ListPackagesHandler>();
        services.AddScoped<ICommandHandler<CreatePackageReservationCommand, Guid>, CreatePackageReservationHandler>();
        services.AddScoped<ICommandHandler<AssignTaskCommand, Guid>, AssignTaskHandler>();
        services.AddScoped<ICommandHandler<TaskTransitionCommand>, TaskTransitionHandler>();
        services.AddScoped<IQueryHandler<ListTasksQuery, HousekeepingTaskPage>, ListTasksHandler>();
        services.AddScoped<IQueryHandler<RoomStatusQuery, RoomStatusReport>, RoomStatusHandler>();
        return services;
    }

    public static Task MigrateHotelDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<HotelDbContext>().Database.MigrateAsync(ct);
    }
}
