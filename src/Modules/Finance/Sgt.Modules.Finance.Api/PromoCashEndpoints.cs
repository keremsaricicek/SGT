using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.PromoCash;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Bekleyen turnuva nakit hareketini uygulayacak kasiyerin açık vardiyası.</summary>
public sealed record ApplyPromoCashRequest(Guid ShiftId, string ReasonCode);

/// <summary>Turnuva giriş ücreti/iade/ödül ve free play maliyet kayıtları (Loyalty olayları): bekleyen/reddedilen kayıtlar görünür; bekleyen nakit kasiyerin vardiyasına uygulanır (çıkışlarda olayı başlatandan farklı kasiyer).</summary>
public static class PromoCashEndpoints
{
    public static IEndpointRouteBuilder MapPromoCashEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/promo-cash").RequireAuthorization(SgtClaims.Policy).WithTags("PromoCash");

        api.MapGet("/", async (string? status, string? kind, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListPromoCashQuery, PromoCashPage> handler, CancellationToken ct) =>
            ParseEnum<PromoCashStatus>(status, out var parsed) && ParseEnum<PromoCashKind>(kind, out var parsedKind)
                ? Results.Ok(await handler.Handle(new ListPromoCashQuery(request.TenantId, parsed, parsedKind, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum/tür filtresi."))
            .RequirePermission("cage.promo_cash:view")
            .Produces<PromoCashPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{movementId:guid}/apply", async (Guid movementId, ApplyPromoCashRequest body, IRequestContext request, ICommandHandler<ApplyPromoCashCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ApplyPromoCashCommand(request.TenantId, movementId, body.ShiftId, audit), ct)).ToHttp()))
            .RequirePermission("cage.promo_cash:apply")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseEnum<T>(string? value, out T? parsed)
        where T : struct, Enum
    {
        parsed = null;
        if (value is null)
        {
            return true;
        }

        if (!Enum.TryParse<T>(value, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
