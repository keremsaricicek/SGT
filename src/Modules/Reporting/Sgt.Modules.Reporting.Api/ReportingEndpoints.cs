using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Reporting.Application.Daily;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Panel;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Application.Targets;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Api;

public sealed record TargetProposalRequest(Guid RequestId, string Period, string Kind, string Currency, decimal Amount, string? Note, string ReasonCode);

public sealed record TargetDecisionRequest(bool Approve, string ReasonCode);

public static class ReportingEndpoints
{
    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/reports").RequireAuthorization(SgtClaims.Policy).WithTags("Reports");

        api.MapGet("/daily", async (DateOnly? date, IRequestContext request, IQueryHandler<GetDailySummaryQuery, DailySummary> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetDailySummaryQuery(request.TenantId, date), ct)))
            .RequirePermission("report.daily:view")
            .Produces<DailySummary>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        // Büyük TV ekranı: salt okuma, kısa TTL'li önbellek (Spec 030).
        api.MapGet("/live-floor", async (int? page, int? pageSize, IRequestContext request, IQueryHandler<GetLiveFloorQuery, LiveFloorView> handler, CancellationToken ct) =>
            page is < 1 || pageSize is < 1 or > GetLiveFloorHandler.MaxPageSize
                ? ResultHttpExtensions.Problem(ReportingErrors.InvalidPage)
                : Results.Ok(await handler.Handle(new GetLiveFloorQuery(request.TenantId, page ?? 1, pageSize ?? 50), ct)))
            .RequirePermission("report.live_floor:view")
            .Produces<LiveFloorView>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        api.MapGet("/management-panel", async (DateOnly? date, IRequestContext request, IQueryHandler<GetManagementPanelQuery, Result<ManagementPanel>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetManagementPanelQuery(request.TenantId, date), ct)).ToHttp(Results.Ok))
            .RequirePermission("report.daily:view")
            .Produces<ManagementPanel>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        MapReports(api);

        var targets = api.MapGroup("/targets");

        targets.MapGet("/proposals", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListTargetProposalsQuery, TargetProposalPage> handler, CancellationToken ct) =>
            status is not null && (!Enum.TryParse<DecisionStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum.")
                : Results.Ok(await handler.Handle(new ListTargetProposalsQuery(request.TenantId, status is null ? null : Enum.Parse<DecisionStatus>(status, true), cursor, limit ?? 50), ct)))
            .RequirePermission("report.targets:view")
            .Produces<TargetProposalPage>(StatusCodes.Status200OK)
            .ProducesQueryProblems();

        targets.MapPost("/proposals", async (TargetProposalRequest body, IRequestContext request, ICommandHandler<ProposeTargetCommand, Guid> handler, CancellationToken ct) =>
            !Enum.TryParse<TargetPeriod>(body.Period, true, out var period) || !Enum.TryParse<TargetKind>(body.Kind, true, out var kind)
                ? ResultHttpExtensions.Problem(ReportingErrors.InvalidTargetKind)
                : await WithReason(body.ReasonCode, request, async audit =>
                    (await handler.Handle(new ProposeTargetCommand(request.TenantId, body.RequestId, period, kind, body.Currency, body.Amount, body.Note, audit), ct))
                    .ToHttp(id => Results.Created("/api/v1/reports/targets/proposals", new CreatedId(id)))))
            .RequirePermission("report.targets:propose")
            .ProducesCreatedCommand();

        targets.MapPost("/proposals/{proposalId:guid}/decision", async (Guid proposalId, TargetDecisionRequest body, IRequestContext request, ICommandHandler<DecideTargetCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new DecideTargetCommand(request.TenantId, proposalId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("report.targets:approve")
            .ProducesNoContentCommand();

        return app;
    }

    /// <summary>Rapor kodu başına sabit uç nokta: yetki kodu rapora bağlıdır (Spec 045 KK8).</summary>
    public static readonly IReadOnlyList<(string Code, string Permission)> ReportRoutes =
    [
        ("cage", "report.cage:view"),
        ("drop-hold", "report.cage:view"),
        ("table-performance", "report.live:view"),
        ("slot-performance", "report.slot:view"),
        ("player-value", "report.player:view"),
        ("host", "report.host:view"),
        ("reconciliation", "report.reconciliation:view"),
        ("fnb", "report.fnb:view"),
        ("accounting", "report.accounting:view"),
        ("hr", "report.hr:view"),
    ];

    private static void MapReports(RouteGroupBuilder api)
    {
        foreach (var (code, permission) in ReportRoutes)
        {
            api.MapGet($"/{code}", async (DateOnly? from, DateOnly? to, int? page, int? pageSize, IRequestContext request, IQueryHandler<RunReportQuery, Result<ReportPage>> handler, CancellationToken ct) =>
                (await handler.Handle(new RunReportQuery(request.TenantId, code, from, to, page ?? 1, pageSize ?? 100), ct)).ToHttp(Results.Ok))
                .RequirePermission(permission)
                .WithName($"Report_{code.Replace('-', '_')}")
                .Produces<ReportPage>(StatusCodes.Status200OK)
                .ProducesQueryProblems();
        }
    }

    private static async Task<IResult> WithReason(string? reason, IRequestContext request, Func<AuditContext, Task<IResult>> action)
    {
        var code = ReasonCode.Create(reason);
        return code.IsFailure ? ResultHttpExtensions.Problem(code.Error) : await action(request.Audit(code.Value));
    }
}
