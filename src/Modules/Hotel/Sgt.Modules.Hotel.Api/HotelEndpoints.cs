using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Application.Setup;

namespace Sgt.Modules.Hotel.Api;

/// <summary>RoomTypeId idempotency anahtarıdır. Fiyat KDV dahil (brüt) gecelik tutar.</summary>
public sealed record DefineRoomTypeRequest(Guid RoomTypeId, string Code, string Name, int MaxOccupancy, string Currency, decimal NightlyRate, decimal TaxRatePercent, string ReasonCode);

public sealed record DefineRoomRequest(Guid RoomId, string Number, int Floor, Guid RoomTypeId, string ReasonCode);

/// <summary>GuestId idempotency anahtarıdır. DocumentType: Passport, NationalId, DriverLicense, Other. Belge numarası ve telefon kişisel veridir.</summary>
public sealed record RegisterGuestRequest(
    Guid GuestId, string FirstName, string LastName, string Nationality, DateOnly? BirthDate, string DocumentType, string DocumentNumber, string? Phone, string ReasonCode);

/// <summary>ReservationId idempotency anahtarıdır. Resepsiyon rezervasyonu doğrudan Onaylı açılır.</summary>
public sealed record CreateReservationRequest(Guid ReservationId, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Adults, Guid? GuestId, string ReasonCode, Guid? RatePlanId = null);

/// <summary>
/// VipLevel: None, Vip, Vvip. Preferences (en çok 500) ve Notes (en çok 1000 karakter) serbest metindir: kişisel veri, sağlık bilgisi, kart/belge numarası YAZMAYIN.
/// Boş metin alanı temizler. Depolamada şifrelenir.
/// </summary>
public sealed record UpdateGuestProfileRequest(string VipLevel, string? Preferences, string? Notes, string ReasonCode);

public sealed record ReservationDecisionRequest(bool Approve, string ReasonCode);

public sealed record GuestAnonymizationRequest(Guid RequestId, string ReasonCode);

public sealed record ReasonRequest(string ReasonCode);

public sealed record AssignGuestRequest(Guid GuestId, string ReasonCode);

public sealed record CheckInRequest(Guid RoomId, string ReasonCode);

/// <summary>Otel ekranları (S Vista; Spec 041–044).</summary>
public static partial class HotelEndpoints
{
    public static IEndpointRouteBuilder MapHotelEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/hotel").RequireAuthorization(SgtClaims.Policy).WithTags("Hotel");
        MapSetup(api);
        MapGuests(api);
        MapReservations(api);
        MapFolios(api);
        MapOperations(api);
        MapCasino(api);
        MapBilling(api);
        MapFrontOffice(api);
        return app;
    }

    static partial void MapFolios(RouteGroupBuilder api);

    static partial void MapOperations(RouteGroupBuilder api);

    static partial void MapCasino(RouteGroupBuilder api);

    static partial void MapFrontOffice(RouteGroupBuilder api);

    private static void MapSetup(RouteGroupBuilder api)
    {
        api.MapPost("/room-types", async (DefineRoomTypeRequest b, IRequestContext r, ICommandHandler<DefineRoomTypeCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineRoomTypeCommand(r.TenantId, b.RoomTypeId, b.Code, b.Name, b.MaxOccupancy, b.Currency, b.NightlyRate, b.TaxRatePercent, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/room-types/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.room_types:define").ProducesCreatedCommand();

        api.MapGet("/room-types", async (IRequestContext r, IQueryHandler<ListRoomTypesQuery, IReadOnlyList<RoomTypeView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListRoomTypesQuery(r.TenantId), ct)))
            .RequirePermission("hotel.room_types:view").Produces<IReadOnlyList<RoomTypeView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/rooms", async (DefineRoomRequest b, IRequestContext r, ICommandHandler<DefineRoomCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DefineRoomCommand(r.TenantId, b.RoomId, b.Number, b.Floor, b.RoomTypeId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/rooms/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.rooms:define").ProducesCreatedCommand();

        api.MapGet("/rooms", async (Guid? roomTypeId, IRequestContext r, IQueryHandler<ListRoomsQuery, IReadOnlyList<RoomView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListRoomsQuery(r.TenantId, roomTypeId), ct)))
            .RequirePermission("hotel.rooms:view").Produces<IReadOnlyList<RoomView>>(StatusCodes.Status200OK).ProducesQueryProblems();
    }

    private static void MapGuests(RouteGroupBuilder api)
    {
        api.MapPost("/guests", async (RegisterGuestRequest b, IRequestContext r, ICommandHandler<RegisterGuestCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new RegisterGuestCommand(r.TenantId, b.GuestId, b.FirstName, b.LastName, b.Nationality, b.BirthDate, b.DocumentType, b.DocumentNumber, b.Phone, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/guests/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.guests:create").ProducesCreatedCommand();

        api.MapGet("/guests", async (string term, string? cursor, int? limit, IRequestContext r, IQueryHandler<SearchGuestsQuery, Result<GuestPage>> h, CancellationToken ct) =>
            (await h.Handle(new SearchGuestsQuery(r.TenantId, term, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.guests:view").Produces<GuestPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/guests/{guestId:guid}", async (Guid guestId, IRequestContext r, IQueryHandler<GetGuestQuery, GuestView?> h, CancellationToken ct) =>
            await h.Handle(new GetGuestQuery(r.TenantId, guestId), ct) is { } guest ? Results.Ok(guest) : ResultHttpExtensions.Problem(Domain.HotelErrors.GuestNotFound))
            .RequirePermission("hotel.guests:view").Produces<GuestView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapPut("/guests/{guestId:guid}/profile", async (Guid guestId, UpdateGuestProfileRequest b, IRequestContext r, ICommandHandler<UpdateGuestProfileCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new UpdateGuestProfileCommand(r.TenantId, guestId, b.VipLevel, b.Preferences, b.Notes, a), ct)).ToHttp()))
            .RequirePermission("hotel.guests:update_profile").ProducesNoContentCommand();

        api.MapGet("/guests/{guestId:guid}/profile", async (Guid guestId, IRequestContext r, IQueryHandler<GetGuestProfileQuery, GuestProfileView?> h, CancellationToken ct) =>
            await h.Handle(new GetGuestProfileQuery(r.TenantId, guestId), ct) is { } profile ? Results.Ok(profile) : ResultHttpExtensions.Problem(Domain.HotelErrors.GuestNotFound))
            .RequirePermission("hotel.guests:view_profile").Produces<GuestProfileView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapPost("/guests/{guestId:guid}/anonymizations", async (Guid guestId, GuestAnonymizationRequest b, IRequestContext r, ICommandHandler<RequestGuestAnonymizationCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RequestGuestAnonymizationCommand(r.TenantId, guestId, b.RequestId, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/guests/{guestId}/anonymizations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.guests:anonymize_request").ProducesCreatedCommand();

        api.MapGet("/guests/{guestId:guid}/anonymizations", async (Guid guestId, IRequestContext r, IQueryHandler<ListGuestAnonymizationsQuery, IReadOnlyList<GuestAnonymizationView>> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListGuestAnonymizationsQuery(r.TenantId, guestId), ct)))
            .RequirePermission("hotel.guests:view").Produces<IReadOnlyList<GuestAnonymizationView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/guests/{guestId:guid}/anonymizations/{requestId:guid}/decision", async (Guid guestId, Guid requestId, ReservationDecisionRequest b, IRequestContext r, ICommandHandler<DecideGuestAnonymizationCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecideGuestAnonymizationCommand(r.TenantId, guestId, requestId, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("hotel.guests:anonymize_approve").ProducesNoContentCommand();
    }

    private static void MapReservations(RouteGroupBuilder api)
    {
        api.MapPost("/reservations", async (CreateReservationRequest b, IRequestContext r, ICommandHandler<CreateReservationCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new CreateReservationCommand(r.TenantId, b.ReservationId, b.RoomTypeId, b.Arrival, b.Departure, b.Adults, b.GuestId, a, b.RatePlanId), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/reservations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.reservations:create").ProducesCreatedCommand();

        api.MapGet("/reservations", async (
            string? status, Guid? roomTypeId, DateOnly? arrivalFrom, DateOnly? arrivalTo, DateTimeOffset? beforeAt, Guid? beforeId, int? take, Guid? playerId,
            IRequestContext r, IQueryHandler<ListReservationsQuery, Result<ReservationPage>> h, CancellationToken ct) =>
            (await h.Handle(new ListReservationsQuery(r.TenantId, status, roomTypeId, arrivalFrom, arrivalTo, beforeAt, beforeId, take ?? 50, playerId), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.reservations:view").Produces<ReservationPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/reservations/{reservationId:guid}", async (Guid reservationId, IRequestContext r, IQueryHandler<GetReservationQuery, ReservationView?> h, CancellationToken ct) =>
            await h.Handle(new GetReservationQuery(r.TenantId, reservationId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(Domain.HotelErrors.ReservationNotFound))
            .RequirePermission("hotel.reservations:view").Produces<ReservationView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapGet("/availability", async (Guid roomTypeId, DateOnly from, DateOnly to, IRequestContext r, IQueryHandler<AvailabilityQuery, Result<AvailabilityView>> h, CancellationToken ct) =>
            (await h.Handle(new AvailabilityQuery(r.TenantId, roomTypeId, from, to), ct)).ToHttp(Results.Ok))
            .RequirePermission("hotel.reservations:view").Produces<AvailabilityView>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/reservations/{reservationId:guid}/decision", async (Guid reservationId, ReservationDecisionRequest b, IRequestContext r, ICommandHandler<DecideReservationCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecideReservationCommand(r.TenantId, reservationId, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("hotel.reservations:approve").ProducesNoContentCommand();

        api.MapPost("/reservations/{reservationId:guid}/cancel", async (Guid reservationId, ReasonRequest b, IRequestContext r, ICommandHandler<CancelReservationCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CancelReservationCommand(r.TenantId, reservationId, a), ct)).ToHttp()))
            .RequirePermission("hotel.reservations:cancel").ProducesNoContentCommand();

        api.MapPost("/reservations/{reservationId:guid}/guest", async (Guid reservationId, AssignGuestRequest b, IRequestContext r, ICommandHandler<AssignGuestCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new AssignGuestCommand(r.TenantId, reservationId, b.GuestId, a), ct)).ToHttp()))
            .RequirePermission("hotel.reservations:assign_guest").ProducesNoContentCommand();

        api.MapPost("/reservations/{reservationId:guid}/no-show", async (Guid reservationId, ReasonRequest b, IRequestContext r, ICommandHandler<NoShowReservationCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new NoShowReservationCommand(r.TenantId, reservationId, a), ct)).ToHttp()))
            .RequirePermission("hotel.frontdesk:no_show").ProducesNoContentCommand();

        api.MapPost("/reservations/{reservationId:guid}/check-in", async (Guid reservationId, CheckInRequest b, IRequestContext r, ICommandHandler<CheckInCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new CheckInCommand(r.TenantId, reservationId, b.RoomId, a), ct)).ToHttp()))
            .RequirePermission("hotel.frontdesk:check_in").ProducesNoContentCommand();
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
