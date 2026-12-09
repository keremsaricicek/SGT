using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Assistant.Application.Actions;
using Sgt.Modules.Assistant.Application.Chat;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Application.Stays;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Api;

public sealed record ChatRequest(Guid? SessionId, string? Message);

public sealed record ConfirmResponse(Guid ResultId);

public sealed record HistoryReasonBody(string ReasonCode);

public sealed record StayRequestBody(Guid RequestId, Guid PlayerId, DateOnly CheckIn, DateOnly CheckOut, int Guests, string? Note, string? ReasonCode);

public sealed record StayDecisionBody(bool Approve, string? ReasonCode);

public static class AssistantEndpoints
{
    private static readonly ReasonCode Ask = ReasonCode.Of("ASSISTANT_ASK");
    private static readonly ReasonCode Confirm = ReasonCode.Of("ASSISTANT_CONFIRM");
    private static readonly ReasonCode Cancel = ReasonCode.Of("ASSISTANT_CANCEL");
    private static readonly ReasonCode Complete = ReasonCode.Of("WORK_ITEM_DONE");

    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/assistant").RequireAuthorization(SgtClaims.Policy).WithTags("Assistant");

        // Sohbet: kullanıcının kimliği ve yetkisiyle çalışır; asistan hiçbir yetki yükseltmez.
        api.MapPost("/chat", async (ChatRequest body, IRequestContext request, ICommandHandler<AskAssistantCommand, AssistantReply> handler, CancellationToken ct) =>
            (await handler.Handle(new AskAssistantCommand(request.TenantId, body.SessionId, body.Message ?? string.Empty, request.Audit(Ask)), ct)).ToHttp(Results.Ok))
            .RequirePermission("assistant.chat:view")
            .Produces<AssistantReply>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapGet("/sessions", async (int? limit, IRequestContext request, IQueryHandler<ListSessionsQuery, IReadOnlyList<SessionSummary>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListSessionsQuery(request.TenantId, request.UserId, limit ?? 20), ct)))
            .RequirePermission("assistant.chat:view")
            .Produces<IReadOnlyList<SessionSummary>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/sessions/{sessionId:guid}", async (Guid sessionId, IRequestContext request, IQueryHandler<GetSessionQuery, Result<SessionView>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetSessionQuery(request.TenantId, request.UserId, sessionId), ct)).ToHttp(Results.Ok))
            .RequirePermission("assistant.chat:view")
            .Produces<SessionView>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, IRequestContext request, ICommandHandler<DeleteSessionCommand> handler, CancellationToken ct) =>
            (await handler.Handle(new DeleteSessionCommand(request.TenantId, request.UserId, sessionId), ct)).ToHttp())
            .RequirePermission("assistant.chat:delete")
            .ProducesNoContentCommand();

        api.MapPost("/proposals/{proposalId:guid}/confirm", async (Guid proposalId, IRequestContext request, ICommandHandler<ConfirmActionCommand, Guid> handler, CancellationToken ct) =>
            (await handler.Handle(new ConfirmActionCommand(request.TenantId, proposalId, request.Audit(Confirm)), ct)).ToHttp(id => Results.Ok(new ConfirmResponse(id))))
            .RequirePermission("assistant.chat:confirm")
            .Produces<ConfirmResponse>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/proposals/{proposalId:guid}/cancel", async (Guid proposalId, IRequestContext request, ICommandHandler<CancelActionCommand> handler, CancellationToken ct) =>
            (await handler.Handle(new CancelActionCommand(request.TenantId, proposalId, request.Audit(Cancel)), ct)).ToHttp())
            .RequirePermission("assistant.chat:confirm")
            .ProducesNoContentCommand();

        api.MapPost("/history/purge", async (IRequestContext request, ICommandHandler<PurgeHistoryCommand, PurgeHistoryResult> handler, CancellationToken ct) =>
            (await handler.Handle(new PurgeHistoryCommand(request.TenantId), ct)).ToHttp(Results.Ok))
            .RequirePermission("assistant.history:purge")
            .Produces<PurgeHistoryResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        api.MapPost("/retention/run", async (HistoryReasonBody body, IRequestContext request, ICommandHandler<RunRetentionCommand, RunRetentionResult> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new RunRetentionCommand(request.TenantId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("assistant.history:destroy")
            .Produces<RunRetentionResult>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        var stays = api.MapGroup("/stay-requests");

        stays.MapPost(string.Empty, async (StayRequestBody body, IRequestContext request, ICommandHandler<CreateStayRequestCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CreateStayRequestCommand(request.TenantId, body.RequestId, body.PlayerId, body.CheckIn, body.CheckOut, body.Guests, body.Note, false, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/assistant/stay-requests", new CreatedId(id)))))
            .RequirePermission("assistant.stay_requests:create")
            .ProducesCreatedCommand();

        stays.MapGet(string.Empty, async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListStayRequestsQuery, StayRequestPage> handler, CancellationToken ct) =>
            status is not null && (!Enum.TryParse<DecisionStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum.")
                : Results.Ok(await handler.Handle(new ListStayRequestsQuery(request.TenantId, status is null ? null : Enum.Parse<DecisionStatus>(status, true), cursor, limit ?? 50), ct)))
            .RequirePermission("assistant.stay_requests:view")
            .Produces<StayRequestPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        stays.MapPost("/{stayRequestId:guid}/decision", async (Guid stayRequestId, StayDecisionBody body, IRequestContext request, ICommandHandler<DecideStayRequestCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideStayRequestCommand(request.TenantId, stayRequestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("assistant.stay_requests:approve")
            .ProducesNoContentCommand();

        var items = api.MapGroup("/work-items");

        items.MapGet(string.Empty, async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListWorkItemsQuery, WorkItemPage> handler, CancellationToken ct) =>
            status is not null && (!Enum.TryParse<WorkItemStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum.")
                : Results.Ok(await handler.Handle(new ListWorkItemsQuery(request.TenantId, status is null ? null : Enum.Parse<WorkItemStatus>(status, true), cursor, limit ?? 50), ct)))
            .RequirePermission("assistant.work_items:view")
            .Produces<WorkItemPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        items.MapPost("/{workItemId:guid}/complete", async (Guid workItemId, IRequestContext request, ICommandHandler<CompleteWorkItemCommand> handler, CancellationToken ct) =>
            (await handler.Handle(new CompleteWorkItemCommand(request.TenantId, workItemId, request.Audit(Complete)), ct)).ToHttp())
            .RequirePermission("assistant.work_items:complete")
            .ProducesNoContentCommand();

        return app;
    }

    private static async Task<IResult> WithReason(string? reason, IRequestContext request, Func<AuditContext, Task<IResult>> action)
    {
        var code = ReasonCode.Create(reason);
        return code.IsFailure ? ResultHttpExtensions.Problem(code.Error) : await action(request.Audit(code.Value));
    }
}
