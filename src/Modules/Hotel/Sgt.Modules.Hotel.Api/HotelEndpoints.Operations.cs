using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Hotel.Application.Operations;

namespace Sgt.Modules.Hotel.Api;

/// <summary>RequestId idempotency anahtarı. Priority: Low, Normal, High, Urgent. OutOfOrder için roomId zorunlu. Açıklamaya kişisel/sağlık verisi yazılmaz.</summary>
public sealed record CreateMaintenanceRequest(Guid RequestId, Guid? RoomId, string? AreaLabel, string Description, string Priority, bool OutOfOrder, string ReasonCode);

/// <summary>ResourceId idempotency anahtarı. Kind: Spa, MeetingRoom. Saatlik fiyat KDV dahil.</summary>
public sealed record DefineServiceResourceRequest(Guid ResourceId, string Code, string Name, string Kind, string Currency, decimal HourlyRate, decimal TaxRatePercent, string ReasonCode);

/// <summary>BookingId idempotency anahtarı. Saatler mutlak zamandır (UTC ofsetli). ReservationId verilirse tamamlanınca folioya yazılır.</summary>
public sealed record BookServiceRequest(Guid BookingId, Guid ResourceId, DateTimeOffset Start, DateTimeOffset End, Guid? ReservationId, string ReasonCode);

public static partial class HotelEndpoints
{
    static partial void MapOperations(RouteGroupBuilder api)
    {
        api.MapPost("/rooms/{roomId:guid}/housekeeping/start", async (Guid roomId, ReasonRequest b, IRequestContext r, ICommandHandler<HousekeepingCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new HousekeepingCommand(r.TenantId, roomId, HousekeepingAction.Start, a), ct)).ToHttp()))
            .RequirePermission("hotel.housekeeping:update").ProducesNoContentCommand();

        api.MapPost("/rooms/{roomId:guid}/housekeeping/finish", async (Guid roomId, ReasonRequest b, IRequestContext r, ICommandHandler<HousekeepingCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new HousekeepingCommand(r.TenantId, roomId, HousekeepingAction.Finish, a), ct)).ToHttp()))
            .RequirePermission("hotel.housekeeping:update").ProducesNoContentCommand();

        api.MapPost("/rooms/{roomId:guid}/housekeeping/inspect", async (Guid roomId, ReasonRequest b, IRequestContext r, ICommandHandler<HousekeepingCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new HousekeepingCommand(r.TenantId, roomId, HousekeepingAction.Inspect, a), ct)).ToHttp()))
            .RequirePermission("hotel.housekeeping:inspect").ProducesNoContentCommand();

        api.MapPost("/maintenance", async (CreateMaintenanceRequest b, IRequestContext r, ICommandHandler<CreateMaintenanceCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CreateMaintenanceCommand(r.TenantId, b.RequestId, b.RoomId, b.AreaLabel, b.Description, b.Priority, b.OutOfOrder, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/maintenance/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.maintenance:create").ProducesCreatedCommand();

        api.MapPost("/maintenance/{requestId:guid}/start", async (Guid requestId, ReasonRequest b, IRequestContext r, ICommandHandler<UpdateMaintenanceCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new UpdateMaintenanceCommand(r.TenantId, requestId, MaintenanceAction.Start, a), ct)).ToHttp()))
            .RequirePermission("hotel.maintenance:update").ProducesNoContentCommand();

        api.MapPost("/maintenance/{requestId:guid}/resolve", async (Guid requestId, ReasonRequest b, IRequestContext r, ICommandHandler<UpdateMaintenanceCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new UpdateMaintenanceCommand(r.TenantId, requestId, MaintenanceAction.Resolve, a), ct)).ToHttp()))
            .RequirePermission("hotel.maintenance:update").ProducesNoContentCommand();

        api.MapGet("/maintenance", async (string? status, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext r, IQueryHandler<ListMaintenanceQuery, MaintenancePage> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListMaintenanceQuery(r.TenantId, status, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("hotel.maintenance:view").Produces<MaintenancePage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/service-resources", async (DefineServiceResourceRequest b, IRequestContext r, ICommandHandler<DefineServiceResourceCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineServiceResourceCommand(r.TenantId, b.ResourceId, b.Code, b.Name, b.Kind, b.Currency, b.HourlyRate, b.TaxRatePercent, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/service-resources/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.services:define").ProducesCreatedCommand();

        api.MapGet("/service-resources", async (IRequestContext r, IQueryHandler<ListServiceResourcesQuery, IReadOnlyList<ServiceResourceView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListServiceResourcesQuery(r.TenantId), ct)))
            .RequirePermission("hotel.services:view").Produces<IReadOnlyList<ServiceResourceView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/service-bookings", async (BookServiceRequest b, IRequestContext r, ICommandHandler<BookServiceCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new BookServiceCommand(r.TenantId, b.BookingId, b.ResourceId, b.Start, b.End, b.ReservationId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/service-bookings/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.services:book").ProducesCreatedCommand();

        api.MapPost("/service-bookings/{bookingId:guid}/complete", async (Guid bookingId, ReasonRequest b, IRequestContext r, ICommandHandler<BookingTransitionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new BookingTransitionCommand(r.TenantId, bookingId, BookingAction.Complete, a), ct)).ToHttp()))
            .RequirePermission("hotel.services:complete").ProducesNoContentCommand();

        api.MapPost("/service-bookings/{bookingId:guid}/cancel", async (Guid bookingId, ReasonRequest b, IRequestContext r, ICommandHandler<BookingTransitionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new BookingTransitionCommand(r.TenantId, bookingId, BookingAction.Cancel, a), ct)).ToHttp()))
            .RequirePermission("hotel.services:book").ProducesNoContentCommand();

        api.MapPost("/service-bookings/{bookingId:guid}/no-show", async (Guid bookingId, ReasonRequest b, IRequestContext r, ICommandHandler<BookingTransitionCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new BookingTransitionCommand(r.TenantId, bookingId, BookingAction.NoShow, a), ct)).ToHttp()))
            .RequirePermission("hotel.services:complete").ProducesNoContentCommand();

        api.MapGet("/service-bookings", async (
            Guid? resourceId, DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset? beforeStart, Guid? beforeId, int? take,
            IRequestContext r, IQueryHandler<ListServiceBookingsQuery, Result<ServiceBookingPage>> h, CancellationToken ct) =>
            (await h.Handle(new ListServiceBookingsQuery(r.TenantId, resourceId, from, to, beforeStart, beforeId, take ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.services:view").Produces<ServiceBookingPage>(StatusCodes.Status200OK).ProducesQueryProblems();
    }
}
