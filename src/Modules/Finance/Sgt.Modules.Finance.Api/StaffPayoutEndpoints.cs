using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Method: Cash (kasiyerin açık vardiyası ShiftId zorunlu) veya Bank (ShiftId verilmez).</summary>
public sealed record ApplyStaffPayoutRequest(string Method, Guid? ShiftId, string ReasonCode);

/// <summary>Personel ödemeleri (bordro net / avans): bekleyen/reddedilen kayıtlar görünür; nakit kasiyerin vardiyasından, banka ödemesi işaretlenerek uygulanır.</summary>
public static class StaffPayoutEndpoints
{
    public static IEndpointRouteBuilder MapStaffPayoutEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/staff-payouts").RequireAuthorization(SgtClaims.Policy).WithTags("StaffPayouts");

        api.MapGet("/", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListStaffPayoutsQuery, StaffPayoutPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListStaffPayoutsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("cage.staff_payouts:view")
            .Produces<StaffPayoutPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{payoutId:guid}/apply", async (Guid payoutId, ApplyStaffPayoutRequest body, IRequestContext request, ICommandHandler<ApplyStaffPayoutCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ApplyStaffPayoutCommand(request.TenantId, payoutId, body.Method, body.ShiftId, audit), ct)).ToHttp()))
            .RequirePermission("cage.staff_payouts:apply")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseStatus(string? status, out StaffPayoutStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<StaffPayoutStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
