using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.HotelCash;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Bekleyen otel nakit hareketini uygulayacak kasiyerin açık vardiyası.</summary>
public sealed record ApplyHotelCashRequest(Guid ShiftId, string ReasonCode);

/// <summary>Otel (S Vista) folio nakit tahsilat/iadeleri: bekleyen/reddedilen kayıtlar görünür; bekleyen nakit kasiyerin vardiyasına uygulanır.</summary>
public static class HotelCashEndpoints
{
    public static IEndpointRouteBuilder MapHotelCashEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/hotel-cash").RequireAuthorization(SgtClaims.Policy).WithTags("HotelCash");

        api.MapGet("/", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListHotelCashQuery, HotelCashPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListHotelCashQuery(request.TenantId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("cage.hotel_cash:view")
            .Produces<HotelCashPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{movementId:guid}/apply", async (Guid movementId, ApplyHotelCashRequest body, IRequestContext request, ICommandHandler<ApplyHotelCashCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ApplyHotelCashCommand(request.TenantId, movementId, body.ShiftId, audit), ct)).ToHttp()))
            .RequirePermission("cage.hotel_cash:apply")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseStatus(string? status, out HotelCashStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<HotelCashStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
