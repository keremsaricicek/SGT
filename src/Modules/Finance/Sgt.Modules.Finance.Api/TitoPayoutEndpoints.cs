using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Kasiyerin açık vardiyası zorunludur (TITO bilet bedeli yalnız nakit ödenir).</summary>
public sealed record PayTitoRequest(Guid ShiftId, string ReasonCode);

/// <summary>TITO bilet ödemeleri (Slot'ta kasada bozdurma istenmiş biletler): bekleyenler listelenir; kasiyer açık vardiyasından nakit öder (ledger).</summary>
public static class TitoPayoutEndpoints
{
    public static IEndpointRouteBuilder MapTitoPayoutEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/tito-payouts").RequireAuthorization(SgtClaims.Policy).WithTags("TitoPayouts");

        api.MapGet("/", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListStaffPayoutsQuery, StaffPayoutPage> handler, CancellationToken ct) =>
            !string.IsNullOrWhiteSpace(status) && !(Enum.TryParse<StaffPayoutStatus>(status, true, out var s) && Enum.IsDefined(s))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi.")
                : Results.Ok(await handler.Handle(new ListStaffPayoutsQuery(request.TenantId, string.IsNullOrWhiteSpace(status) ? null : Enum.Parse<StaffPayoutStatus>(status, true), cursor, limit ?? 50, StaffPayoutScope.Tito), ct)))
            .RequirePermission("cage.tito:view")
            .Produces<StaffPayoutPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{payoutId:guid}/pay", async (Guid payoutId, PayTitoRequest body, IRequestContext request, ICommandHandler<ApplyStaffPayoutCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ApplyStaffPayoutCommand(request.TenantId, payoutId, nameof(StaffPayoutMethod.Cash), body.ShiftId, audit, StaffPayoutScope.Tito), ct)).ToHttp()))
            .RequirePermission("cage.tito:redeem")
            .ProducesNoContentCommand();

        return app;
    }
}
