using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Hotel.Application.Casino;

namespace Sgt.Modules.Hotel.Api;

public sealed record LinkPlayerRequest(Guid PlayerId, string ReasonCode);

/// <summary>ReservationId idempotency anahtarı. Source: CasinoHost veya Marketing. Kısıtlı oyuncu için talep açılamaz; farklı kullanıcı onaylar.</summary>
public sealed record CasinoReservationRequest(Guid ReservationId, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Adults, Guid PlayerId, string Source, string ReasonCode);

public sealed record AssignUnmatchedRequest(Guid ReservationId, string ReasonCode);

public sealed record RejectUnmatchedRequest(string Note, string ReasonCode);

public static partial class HotelEndpoints
{
    static partial void MapCasino(RouteGroupBuilder api)
    {
        api.MapPost("/guests/{guestId:guid}/link-player", async (Guid guestId, LinkPlayerRequest b, IRequestContext r, ICommandHandler<LinkGuestPlayerCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new LinkGuestPlayerCommand(r.TenantId, guestId, b.PlayerId, a), ct)).ToHttp()))
            .RequirePermission("hotel.casino:link").ProducesNoContentCommand();

        api.MapPost("/reservations/casino-request", async (CasinoReservationRequest b, IRequestContext r, ICommandHandler<RequestCasinoReservationCommand, Guid> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(
                new RequestCasinoReservationCommand(r.TenantId, b.ReservationId, b.RoomTypeId, b.Arrival, b.Departure, b.Adults, b.PlayerId, b.Source, a), ct))
                .ToHttp(id => Results.Created($"/api/v1/hotel/reservations/{id}", new CreatedId(id)))))
            .RequirePermission("hotel.reservations:request").ProducesCreatedCommand();

        api.MapGet("/unmatched-charges", async (string? status, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext r, IQueryHandler<ListUnmatchedQuery, UnmatchedChargePage> h, CancellationToken ct) =>
            Results.Ok(await h.Handle(new ListUnmatchedQuery(r.TenantId, status, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("hotel.folios:view").Produces<UnmatchedChargePage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/unmatched-charges/{paymentId:guid}/assign", async (Guid paymentId, AssignUnmatchedRequest b, IRequestContext r, ICommandHandler<AssignUnmatchedCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new AssignUnmatchedCommand(r.TenantId, paymentId, b.ReservationId, a), ct)).ToHttp()))
            .RequirePermission("hotel.folios:assign_unmatched").ProducesNoContentCommand();

        api.MapPost("/unmatched-charges/{paymentId:guid}/reject", async (Guid paymentId, RejectUnmatchedRequest b, IRequestContext r, ICommandHandler<RejectUnmatchedCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RejectUnmatchedCommand(r.TenantId, paymentId, b.Note, a), ct)).ToHttp()))
            .RequirePermission("hotel.folios:reject_unmatched").ProducesNoContentCommand();
    }
}
