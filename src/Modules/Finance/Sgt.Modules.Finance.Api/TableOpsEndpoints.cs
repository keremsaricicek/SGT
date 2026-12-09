using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Finance.Application.TableOps;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Api;

/// <summary>Masa fill/credit isteği (Spec 055). Lines yalnız chip/plak, masa para biriminde; Note zorunlu (kişisel veri yazmayın).</summary>
public sealed record TableMovementRequest(Guid RequestId, string TableCode, IReadOnlyList<DrawerAmount> Lines, string? Note, string ReasonCode);

public sealed record OpenDropSessionRequest(Guid RequestId, string ReasonCode);

public sealed record DropReasonRequest(string ReasonCode);

/// <summary>Drop sayımı girişi (Spec 056): Counted sayılan nakit, Expected pit'in bildirdiği beklenen nakit (aynı para birimleri).</summary>
public sealed record DropCountRequest(
    Guid RequestId, Guid SessionId, string TableCode, IReadOnlyList<DrawerAmount> Counted, IReadOnlyList<DrawerAmount> Expected, string? Note, string ReasonCode);

public sealed record DropCorrectionRequest(Guid RequestId, string? Note, string ReasonCode);

/// <summary>Masa fill/credit, drop sayım oturumu, sayım girişi ve düzeltmesi (Spec 055, 056). Ekran izinleri: live.chips, live.drop.</summary>
public static class TableOpsEndpoints
{
    private static readonly VaultOperationKind[] MovementKinds = [VaultOperationKind.TableFill, VaultOperationKind.TableCredit];
    private static readonly VaultOperationKind[] DropKinds = [VaultOperationKind.TableDrop, VaultOperationKind.TableDropCorrection];

    public static IEndpointRouteBuilder MapTableOpsEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/table-ops").RequireAuthorization(SgtClaims.Policy).WithTags("TableOps");

        api.MapGet("/stock", async (IRequestContext request, IQueryHandler<GetTableStockQuery, TableStockResult> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetTableStockQuery(request.TenantId), ct)))
            .RequirePermission("live.chips:view")
            .Produces<TableStockResult>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/movements", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListTableOperationsQuery, TableOperationPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListTableOperationsQuery(request.TenantId, TableOpsFamily.Movements, parsed, null, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("live.chips:view")
            .Produces<TableOperationPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/fills", (TableMovementRequest body, IRequestContext request, ICommandHandler<RequestTableMovementCommand, Guid> handler, CancellationToken ct) =>
            Movement(body, VaultOperationKind.TableFill, request, handler, ct))
            .RequirePermission("live.chips:request")
            .ProducesCreatedCommand();

        api.MapPost("/credits", (TableMovementRequest body, IRequestContext request, ICommandHandler<RequestTableMovementCommand, Guid> handler, CancellationToken ct) =>
            Movement(body, VaultOperationKind.TableCredit, request, handler, ct))
            .RequirePermission("live.chips:request")
            .ProducesCreatedCommand();

        api.MapPost("/movements/{operationId:guid}/decision", (Guid operationId, VaultDecisionRequest body, IRequestContext request, ICommandHandler<DecideTableOperationCommand> handler, CancellationToken ct) =>
            Decision(operationId, body, MovementKinds, request, handler, ct))
            .RequirePermission("live.chips:approve")
            .ProducesNoContentCommand();

        api.MapGet("/drop-sessions", async (string? cursor, int? limit, IRequestContext request, IQueryHandler<ListDropSessionsQuery, DropSessionPage> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListDropSessionsQuery(request.TenantId, cursor, limit ?? 30), ct)))
            .RequirePermission("live.drop:view")
            .Produces<DropSessionPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/drop-sessions", async (OpenDropSessionRequest body, IRequestContext request, ICommandHandler<OpenDropSessionCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new OpenDropSessionCommand(request.TenantId, body.RequestId, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/table-ops/drop-sessions/{id}", new CreatedId(id)))))
            .RequirePermission("live.drop:session")
            .ProducesCreatedCommand();

        api.MapPost("/drop-sessions/{sessionId:guid}/close", async (Guid sessionId, DropReasonRequest body, IRequestContext request, ICommandHandler<CloseDropSessionCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CloseDropSessionCommand(request.TenantId, sessionId, audit), ct)).ToHttp()))
            .RequirePermission("live.drop:session")
            .ProducesNoContentCommand();

        api.MapGet("/drops", async (string? status, Guid? sessionId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListTableOperationsQuery, TableOperationPage> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? Results.Ok(await handler.Handle(new ListTableOperationsQuery(request.TenantId, TableOpsFamily.Drops, parsed, sessionId, cursor, limit ?? 50), ct))
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum filtresi."))
            .RequirePermission("live.drop:view")
            .Produces<TableOperationPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapPost("/drops", async (DropCountRequest body, IRequestContext request, ICommandHandler<RequestDropCountCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestDropCountCommand(request.TenantId, body.RequestId, body.SessionId, body.TableCode, body.Counted, body.Expected, body.Note, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/table-ops/drops", new CreatedId(id)))))
            .RequirePermission("live.drop:enter")
            .ProducesCreatedCommand();

        api.MapPost("/drops/{operationId:guid}/corrections", async (Guid operationId, DropCorrectionRequest body, IRequestContext request, ICommandHandler<RequestDropCorrectionCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestDropCorrectionCommand(request.TenantId, body.RequestId, operationId, body.Note, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/table-ops/drops", new CreatedId(id)))))
            .RequirePermission("live.drop:correct")
            .ProducesCreatedCommand();

        api.MapPost("/drops/{operationId:guid}/decision", (Guid operationId, VaultDecisionRequest body, IRequestContext request, ICommandHandler<DecideTableOperationCommand> handler, CancellationToken ct) =>
            Decision(operationId, body, DropKinds, request, handler, ct))
            .RequirePermission("live.drop:approve")
            .ProducesNoContentCommand();

        return app;
    }

    private static async Task<IResult> Movement(
        TableMovementRequest body, VaultOperationKind kind, IRequestContext request, ICommandHandler<RequestTableMovementCommand, Guid> handler, CancellationToken ct) =>
        await WithReason(body.ReasonCode, request, async audit =>
            (await handler.Handle(new RequestTableMovementCommand(request.TenantId, body.RequestId, kind, body.TableCode, body.Lines, body.Note, audit), ct))
            .ToHttp(id => Results.Created("/api/v1/table-ops/movements", new CreatedId(id))));

    private static async Task<IResult> Decision(
        Guid operationId, VaultDecisionRequest body, VaultOperationKind[] kinds, IRequestContext request, ICommandHandler<DecideTableOperationCommand> handler, CancellationToken ct) =>
        await WithReason(body.ReasonCode, request, async audit =>
            (await handler.Handle(new DecideTableOperationCommand(request.TenantId, operationId, body.Approve, kinds, audit), ct)).ToHttp());

    private static bool ParseStatus(string? status, out DecisionStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (!Enum.TryParse<DecisionStatus>(status, true, out var s) || !Enum.IsDefined(s))
        {
            return false;
        }

        parsed = s;
        return true;
    }

    private static async Task<IResult> WithReason(string? reasonCode, IRequestContext request, Func<AuditContext, Task<IResult>> run)
    {
        var reason = ReasonCode.Create(reasonCode);
        return reason.IsSuccess ? await run(request.Audit(reason.Value)) : ResultHttpExtensions.Problem(reason.Error);
    }
}
