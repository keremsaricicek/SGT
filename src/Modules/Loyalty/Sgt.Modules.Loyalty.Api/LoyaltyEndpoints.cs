using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Loyalty.Application.Adjustments;
using Sgt.Modules.Loyalty.Application.Comps;
using Sgt.Modules.Loyalty.Application.DirectComps;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Application.Summary;

namespace Sgt.Modules.Loyalty.Api;

/// <summary>RequestId: istemcinin ürettiği idempotency anahtarı; aynı anahtar ikinci istek açmaz.</summary>
public sealed record PointsRequest(Guid RequestId, Guid PlayerId, long Points, string Text, string ReasonCode);

public sealed record DecisionRequest(bool Approve, string ReasonCode);

public sealed record EarningRuleRequest(decimal TryPerPoint, string ReasonCode);

/// <summary>CompId idempotency anahtarı. Kind: Food, Room, Transport, Cashback, Cash. Text'e kişisel/sağlık verisi yazılmaz.</summary>
public sealed record GiveCompRequest(Guid CompId, Guid PlayerId, string Kind, string Currency, decimal Amount, string Text, string ReasonCode);

/// <summary>ProposalId idempotency anahtarı.</summary>
public sealed record CompPolicyProposalRequest(Guid ProposalId, decimal MaxPerComp, decimal ApprovalThreshold, decimal DailyUserLimit, string ReasonCode);

/// <summary>Loyalty ekranları (Spec 008, 022).</summary>
public static class LoyaltyEndpoints
{
    public static IEndpointRouteBuilder MapLoyaltyEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/loyalty").RequireAuthorization(SgtClaims.Policy).WithTags("Loyalty");

        api.MapGet("/players/{playerId:guid}", async (Guid playerId, IRequestContext request, IQueryHandler<GetLoyaltySummaryQuery, LoyaltySummary> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetLoyaltySummaryQuery(request.TenantId, playerId), ct)))
            .RequirePermission("loyalty.points:view")
            .Produces<LoyaltySummary>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/adjustments", async (PointsRequest body, IRequestContext request, ICommandHandler<RequestPointsAdjustmentCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestPointsAdjustmentCommand(request.TenantId, body.RequestId, body.PlayerId, body.Points, body.Text, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/adjustments/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.points:adjust")
            .ProducesCreatedCommand();

        api.MapPost("/adjustments/{requestId:guid}/decision", async (Guid requestId, DecisionRequest body, IRequestContext request, ICommandHandler<DecidePointsAdjustmentCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecidePointsAdjustmentCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.points:approve")
            .ProducesNoContentCommand();

        api.MapPost("/comps", async (PointsRequest body, IRequestContext request, ICommandHandler<RequestCompCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestCompCommand(request.TenantId, body.RequestId, body.PlayerId, body.Points, body.Text, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/comps/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.comp:request")
            .ProducesCreatedCommand();

        api.MapPost("/comps/{requestId:guid}/decision", async (Guid requestId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideCompCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideCompCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.comp:approve")
            .ProducesNoContentCommand();

        MapDirectComps(api);

        api.MapPut("/rules/earning", async (EarningRuleRequest body, IRequestContext request, ICommandHandler<SetEarningRuleCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetEarningRuleCommand(request.TenantId, body.TryPerPoint, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.rules:define")
            .ProducesNoContentCommand();

        return app;
    }

    private static void MapDirectComps(RouteGroupBuilder api)
    {
        api.MapPost("/direct-comps", async (GiveCompRequest body, IRequestContext request, ICommandHandler<GiveDirectCompCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new GiveDirectCompCommand(request.TenantId, body.CompId, body.PlayerId, body.Kind, body.Currency, body.Amount, body.Text, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/direct-comps/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.comp:give")
            .ProducesCreatedCommand();

        api.MapPost("/direct-comps/{compId:guid}/decision", async (Guid compId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideDirectCompCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideDirectCompCommand(request.TenantId, compId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.comp:approve")
            .ProducesNoContentCommand();

        api.MapGet("/direct-comps", async (Guid? playerId, string? status, DateTimeOffset? beforeAt, Guid? beforeId, int? take, IRequestContext request, IQueryHandler<ListDirectCompsQuery, DirectCompPage> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListDirectCompsQuery(request.TenantId, playerId, status, beforeAt, beforeId, take ?? 50), ct)))
            .RequirePermission("loyalty.comp:view")
            .Produces<DirectCompPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/comp-policy", async (IRequestContext request, IQueryHandler<GetCompPolicyQuery, CompPolicyView> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetCompPolicyQuery(request.TenantId), ct)))
            .RequirePermission("loyalty.comp:view")
            .Produces<CompPolicyView>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/comp-policy/proposals", async (CompPolicyProposalRequest body, IRequestContext request, ICommandHandler<ProposeCompPolicyCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ProposeCompPolicyCommand(request.TenantId, body.ProposalId, body.MaxPerComp, body.ApprovalThreshold, body.DailyUserLimit, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/loyalty/comp-policy/proposals/{id}", new CreatedId(id)))))
            .RequirePermission("loyalty.comp:policy_propose")
            .ProducesCreatedCommand();

        api.MapPost("/comp-policy/proposals/{proposalId:guid}/decision", async (Guid proposalId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideCompPolicyCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideCompPolicyCommand(request.TenantId, proposalId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("loyalty.comp:policy_approve")
            .ProducesNoContentCommand();
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
