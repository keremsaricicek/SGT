using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Slot.Application.Progressive;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Api;

/// <summary>JackpotId idempotency anahtarıdır. Ad serbest metindir: kişisel/sağlık verisi yazılmaz.</summary>
public sealed record DefineProgressiveRequest(
    Guid JackpotId, string Code, string Name, ProgressiveLevel Level, string Currency, decimal Seed, decimal ContributionPercent, string ReasonCode, decimal? Ceiling = null);

public sealed record ProgressiveActiveRequest(bool Active, string ReasonCode);

/// <summary>RequestId idempotency anahtarıdır; ContributionBase jackpot para biriminde oynanan tutar.</summary>
public sealed record ContributeProgressiveRequest(Guid RequestId, decimal ContributionBase, string ReasonCode);


/// <summary>HitId idempotency anahtarı; not kişisel/sağlık verisi içermez.</summary>
public sealed record RequestProgressiveHitRequest(Guid HitId, string AssetNumber, string ReasonCode, string? Note = null);

public sealed record DecideProgressiveHitRequest(bool Approve, decimal ExpectedAmount, string ReasonCode);

public static class SlotProgressiveEndpoints
{
    public static IEndpointRouteBuilder MapSlotProgressiveEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/progressives", async (int? take, IRequestContext request, IQueryHandler<ListProgressivesQuery, IReadOnlyList<ProgressiveView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListProgressivesQuery(request.TenantId, take ?? 100), ct)))
            .RequirePermission("slot.progressive:view")
            .Produces<IReadOnlyList<ProgressiveView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/progressives", async (DefineProgressiveRequest body, IRequestContext request, ICommandHandler<DefineProgressiveCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DefineProgressiveCommand(
                    request.TenantId, body.JackpotId, body.Code, body.Name, body.Level, body.Currency, body.Seed, body.ContributionPercent, body.Ceiling, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/progressives/{id}", new CreatedId(id)))))
            .RequirePermission("slot.progressive:define")
            .ProducesCreatedCommand();

        api.MapPost("/progressives/{jackpotId:guid}/active", async (Guid jackpotId, ProgressiveActiveRequest body, IRequestContext request, ICommandHandler<SetProgressiveActiveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new SetProgressiveActiveCommand(request.TenantId, jackpotId, body.Active, audit), ct)).ToHttp()))
            .RequirePermission("slot.progressive:define")
            .ProducesNoContentCommand();

        api.MapPost("/progressives/{jackpotId:guid}/contributions", async (Guid jackpotId, ContributeProgressiveRequest body, IRequestContext request, ICommandHandler<ContributeProgressiveCommand, ContributionResult> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ContributeProgressiveCommand(request.TenantId, jackpotId, body.RequestId, body.ContributionBase, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("slot.progressive:contribute")
            .Produces<ContributionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/progressives/{jackpotId:guid}/movements", async (Guid jackpotId, int? take, IRequestContext request, IQueryHandler<ProgressiveMovementsQuery, IReadOnlyList<ProgressiveMovementView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ProgressiveMovementsQuery(request.TenantId, jackpotId, take ?? 100), ct)))
            .RequirePermission("slot.progressive:view")
            .Produces<IReadOnlyList<ProgressiveMovementView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/progressives/{jackpotId:guid}/hits", async (Guid jackpotId, RequestProgressiveHitRequest body, IRequestContext request, ICommandHandler<RequestProgressiveHitCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestProgressiveHitCommand(request.TenantId, body.HitId, jackpotId, body.AssetNumber, body.Note ?? string.Empty, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/slot/progressive-hits/{id}", new CreatedId(id)))))
            .RequirePermission("slot.progressive:request_hit")
            .ProducesCreatedCommand();

        api.MapGet("/progressive-hits", async (bool? pendingOnly, int? take, IRequestContext request, IQueryHandler<ListProgressiveHitsQuery, IReadOnlyList<ProgressiveHitView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListProgressiveHitsQuery(request.TenantId, pendingOnly ?? true, take ?? 100), ct)))
            .RequirePermission("slot.progressive:view")
            .Produces<IReadOnlyList<ProgressiveHitView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/progressive-hits/{hitId:guid}/decide", async (Guid hitId, DecideProgressiveHitRequest body, IRequestContext request, ICommandHandler<DecideProgressiveHitCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideProgressiveHitCommand(request.TenantId, hitId, body.Approve, body.ExpectedAmount, audit), ct)).ToHttp()))
            .RequirePermission("slot.progressive:approve_hit")
            .ProducesNoContentCommand();

        return api;
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
