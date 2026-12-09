using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Audit.Application.Incidents;
using Sgt.Modules.Audit.Application.Search;
using Sgt.Modules.Audit.Domain;

namespace Sgt.Modules.Audit.Api;

/// <summary>Serbest metin alanlarına kişisel/sağlık verisi yazmayın (oyuncu yalnız numarasıyla anılır).</summary>
public sealed record OpenIncidentRequest(
    Guid IncidentId, string Title, string Category, string Severity, string Location, string? CameraRef, string? PlayerNumber, string Description, DateTimeOffset OccurredAt, string ReasonCode);

public sealed record AddIncidentNoteRequest(Guid NoteId, string Text, string ReasonCode);

public sealed record RequestIncidentCloseRequest(string Resolution, string ReasonCode);

public sealed record IncidentDecisionRequest(bool Approve, string ReasonCode);

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/audit").RequireAuthorization(SgtClaims.Policy).WithTags("Audit");
        api.MapGet("/entries", async (
                DateTimeOffset? from,
                DateTimeOffset? to,
                Guid? actorId,
                Guid? correlationId,
                int? take,
                IRequestContext request,
                IQueryHandler<SearchAuditEntriesQuery, IReadOnlyList<AuditEntryView>> handler,
                CancellationToken ct) =>
                Results.Ok(await handler.Handle(
                    new SearchAuditEntriesQuery(
                        request.TenantId, from, to, actorId is { } a ? new UserId(a) : null, correlationId, take ?? 100),
                    ct)))
            .RequirePermission("admin.audit:view")
            .Produces<IReadOnlyList<AuditEntryView>>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        MapIncidents(api);
        return app;
    }

    private static void MapIncidents(RouteGroupBuilder api)
    {
        api.MapPost("/incidents", async (OpenIncidentRequest b, IRequestContext r, ICommandHandler<OpenIncidentCommand, Guid> h, CancellationToken ct) =>
            !Enum.TryParse<IncidentCategory>(b.Category, true, out var category) || !Enum.IsDefined(category) || !Enum.TryParse<IncidentSeverity>(b.Severity, true, out var severity) || !Enum.IsDefined(severity)
                ? ResultHttpExtensions.Problem(IncidentErrors.InvalidEnum)
                : await WithReason(b.ReasonCode, r, async a =>
                    (await h.Handle(new OpenIncidentCommand(r.TenantId, b.IncidentId, b.Title, category, severity, b.Location, b.CameraRef, b.PlayerNumber, b.Description, b.OccurredAt, a), ct))
                    .ToHttp(id => Results.Created($"/api/v1/audit/incidents/{id}", new CreatedId(id)))))
            .RequirePermission("surveillance.incidents:open").ProducesCreatedCommand();

        api.MapGet("/incidents", async (string? status, string? category, DateTimeOffset? from, DateTimeOffset? to, string? cursor, int? limit, IRequestContext r,
                IQueryHandler<ListIncidentsQuery, Result<IncidentPage>> h, CancellationToken ct) =>
            !TryParse<IncidentStatus>(status, out var s) || !TryParse<IncidentCategory>(category, out var c)
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum veya tür.")
                : (await h.Handle(new ListIncidentsQuery(r.TenantId, s, c, from, to, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("surveillance.incidents:view").Produces<IncidentPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/incidents/{id:guid}", async (Guid id, IRequestContext r, IQueryHandler<GetIncidentQuery, Result<IncidentReportView>> h, CancellationToken ct) =>
            (await h.Handle(new GetIncidentQuery(r.TenantId, id), ct)).ToHttp(Results.Ok))
            .RequirePermission("surveillance.incidents:view").Produces<IncidentReportView>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/incidents/{id:guid}/report", async (Guid id, IRequestContext r, IQueryHandler<GetIncidentQuery, Result<IncidentReportView>> h, CancellationToken ct) =>
            (await h.Handle(new GetIncidentQuery(r.TenantId, id), ct)).ToHttp(Results.Ok))
            .RequirePermission("surveillance.incidents:view").Produces<IncidentReportView>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/incidents/{id:guid}/notes", async (Guid id, AddIncidentNoteRequest b, IRequestContext r, ICommandHandler<AddIncidentNoteCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new AddIncidentNoteCommand(r.TenantId, id, b.NoteId, b.Text, a), ct)).ToHttp()))
            .RequirePermission("surveillance.incidents:note").ProducesNoContentCommand();

        api.MapPost("/incidents/{id:guid}/close-requests", async (Guid id, RequestIncidentCloseRequest b, IRequestContext r, ICommandHandler<RequestIncidentCloseCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new RequestIncidentCloseCommand(r.TenantId, id, b.Resolution, a), ct)).ToHttp()))
            .RequirePermission("surveillance.incidents:close").ProducesNoContentCommand();

        api.MapPost("/incidents/{id:guid}/close-decision", async (Guid id, IncidentDecisionRequest b, IRequestContext r, ICommandHandler<DecideIncidentCloseCommand> h, CancellationToken ct) =>
            await WithReason(b.ReasonCode, r, async a => (await h.Handle(new DecideIncidentCloseCommand(r.TenantId, id, b.Approve, a), ct)).ToHttp()))
            .RequirePermission("surveillance.incidents:approve_close").ProducesNoContentCommand();
    }

    private static bool TryParse<T>(string? value, out T? parsed)
        where T : struct, Enum
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (Enum.TryParse<T>(value, true, out var p) && Enum.IsDefined(p))
        {
            parsed = p;
            return true;
        }

        return false;
    }

    private static async Task<IResult> WithReason(string? reason, IRequestContext request, Func<AuditContext, Task<IResult>> action)
    {
        var code = ReasonCode.Create(reason);
        return code.IsFailure ? ResultHttpExtensions.Problem(code.Error) : await action(request.Audit(code.Value));
    }
}
