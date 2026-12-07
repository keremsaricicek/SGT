using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Kasiyerin açık vardiyası zorunlu (el ödemesi yalnız nakit ödenir).</summary>
public sealed record PayHandpayRequest(Guid ShiftId, string ReasonCode);

/// <summary>El ödemeleri kasa ödemesi (Slot'ta dört gözle onaylanmış): bekleyen kayıtlar listelenir; kasiyer açık vardiyasından nakit öder (ledger).</summary>
public static class HandpayPayoutEndpoints
{
    public static IEndpointRouteBuilder MapHandpayPayoutEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/handpay-payouts").RequireAuthorization(SgtClaims.Policy).WithTags("HandpayPayouts");

        api.MapGet("/", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListStaffPayoutsQuery, StaffPayoutPage> handler, CancellationToken ct) =>
            !string.IsNullOrWhiteSpace(status) && !(Enum.TryParse<StaffPayoutStatus>(status, true, out var s) && Enum.IsDefined(s))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi.")
                : Results.Ok(await handler.Handle(new ListStaffPayoutsQuery(request.TenantId, string.IsNullOrWhiteSpace(status) ? null : Enum.Parse<StaffPayoutStatus>(status, true), cursor, limit ?? 50, Scope: StaffPayoutScope.Handpay), ct)))
            .RequirePermission("cage.handpay:view")
            .Produces<StaffPayoutPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{payoutId:guid}/pay", async (Guid payoutId, PayHandpayRequest body, IRequestContext request, ICommandHandler<ApplyStaffPayoutCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ApplyStaffPayoutCommand(request.TenantId, payoutId, nameof(StaffPayoutMethod.Cash), body.ShiftId, audit, Scope: StaffPayoutScope.Handpay), ct)).ToHttp()))
            .RequirePermission("cage.handpay:pay")
            .ProducesNoContentCommand();

        return app;
    }
}
