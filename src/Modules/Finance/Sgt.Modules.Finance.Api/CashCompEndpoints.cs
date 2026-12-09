using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.CashComps;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Nakit comp ödemesi (Spec 019): comp kimliği idempotency anahtarıdır; ödeme kasiyerin açık vardiyasından yapılır.</summary>
public sealed record PayCashCompRequest(Guid ShiftId, string ReasonCode);

public sealed record CashCompDecisionRequest(bool Approve, string ReasonCode);

/// <summary>Nakit comp ödeme uçları (Spec 019 KK1). Para hareketi uçları insan uzman finans onayına tabidir.</summary>
public static class CashCompEndpoints
{
    public static IEndpointRouteBuilder MapCashCompEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/cash-comps").RequireAuthorization(SgtClaims.Policy).WithTags("CashComps");

        api.MapGet("/", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListCashCompPayoutsQuery, CashCompPayoutPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListCashCompPayoutsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("cage.comp_payout:view")
            .Produces<CashCompPayoutPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/{compId:guid}/payment", async (Guid compId, PayCashCompRequest body, IRequestContext request, ICommandHandler<PayCashCompCommand, CashCompPayoutResult> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new PayCashCompCommand(request.TenantId, compId, body.ShiftId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("cage.comp_payout:pay")
            .Produces<CashCompPayoutResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/{compId:guid}/decision", async (Guid compId, CashCompDecisionRequest body, IRequestContext request, ICommandHandler<DecideCashCompPayoutCommand> handler, CancellationToken ct) =>
            await PlayerAccountEndpoints.WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideCashCompPayoutCommand(request.TenantId, compId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("cage.comp_payout:approve")
            .ProducesNoContentCommand();

        return app;
    }

    private static bool ParseStatus(string? status, out CashCompPayoutStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<CashCompPayoutStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }
}
