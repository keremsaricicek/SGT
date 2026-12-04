using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.FbCash;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Bekleyen F&B nakdini uygulayacak kasiyerin açık vardiyası.</summary>
public sealed record ApplyFbCashRequest(Guid ShiftId, string ReasonCode);

/// <summary>F&B nakit tahsilatları (Spec 033 KK3): bekleyen/reddedilen kayıtlar görünür; bekleyen nakit kasiyerin vardiyasına uygulanır.</summary>
public static class FbCashEndpoints
{
    public static IEndpointRouteBuilder MapFbCashEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/fb-cash").RequireAuthorization(SgtClaims.Policy).WithTags("FbCash");

        api.MapGet("/", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListFbCashReceiptsQuery, FbCashReceiptPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListFbCashReceiptsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("cage.fb_cash:view")
            .Produces<FbCashReceiptPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{paymentId:guid}/apply", async (Guid paymentId, ApplyFbCashRequest body, IRequestContext request, ICommandHandler<ApplyFbCashCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ApplyFbCashCommand(request.TenantId, paymentId, body.ShiftId, audit), ct)).ToHttp()))
            .RequirePermission("cage.fb_cash:apply")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseStatus(string? status, out FbCashReceiptStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<FbCashReceiptStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
