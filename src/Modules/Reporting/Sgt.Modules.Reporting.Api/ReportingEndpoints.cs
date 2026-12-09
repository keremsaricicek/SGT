using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Reporting.Application.Daily;
using Sgt.Modules.Reporting.Application.Export;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Official;
using Sgt.Modules.Reporting.Application.Panel;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Application.Targets;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Api;

public sealed record TargetProposalRequest(Guid RequestId, string Period, string Kind, string Currency, decimal Amount, string? Note, string ReasonCode);

public sealed record ExportRequest(Guid RequestId, string ReportCode, DateOnly? From, DateOnly? To, string Format, string ReasonCode);

/// <summary>Eşikler para birimi → tutar (boş = izlenmez). Serbest alanlara kişisel veri yazmayın.</summary>
public sealed record OfficialSettingsProposalRequest(Guid RequestId, bool Enabled, Dictionary<string, decimal?>? Thresholds, decimal? TaxPercent, string? TaxNumber, string ReasonCode);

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
        MapExports(api.MapGroup("/exports"));

        MapOfficialSettings(api.MapGroup("/official-settings"));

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

    private static void MapOfficialSettings(RouteGroupBuilder settings)
    {
        settings.MapGet("/", async (IRequestContext request, IQueryHandler<GetOfficialSettingsQuery, OfficialSettingsView> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new GetOfficialSettingsQuery(request.TenantId), ct)))
            .RequirePermission("report.official_settings:view").Produces<OfficialSettingsView>(StatusCodes.Status200OK).ProducesQueryProblems();

        settings.MapGet("/proposals", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListOfficialSettingsProposalsQuery, OfficialSettingsProposalPage> handler, CancellationToken ct) =>
            status is not null && (!Enum.TryParse<DecisionStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum.")
                : Results.Ok(await handler.Handle(new ListOfficialSettingsProposalsQuery(request.TenantId, status is null ? null : Enum.Parse<DecisionStatus>(status, true), cursor, limit ?? 50), ct)))
            .RequirePermission("report.official_settings:view").Produces<OfficialSettingsProposalPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        settings.MapPost("/proposals", async (OfficialSettingsProposalRequest body, IRequestContext request, ICommandHandler<ProposeOfficialSettingsCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ProposeOfficialSettingsCommand(request.TenantId, body.RequestId, body.Enabled, body.Thresholds, body.TaxPercent, body.TaxNumber, audit), ct))
                .ToHttp(id => Results.Created("/api/v1/reports/official-settings/proposals", new CreatedId(id)))))
            .RequirePermission("report.official_settings:propose").ProducesCreatedCommand();

        settings.MapPost("/proposals/{proposalId:guid}/decision", async (Guid proposalId, TargetDecisionRequest body, IRequestContext request, ICommandHandler<DecideOfficialSettingsCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideOfficialSettingsCommand(request.TenantId, proposalId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("report.official_settings:approve").ProducesNoContentCommand();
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
        ("hotel-arrivals", "report.hotel:view"),
        ("hotel-departures", "report.hotel:view"),
        ("hotel-occupancy", "report.hotel:view"),
        ("hotel-revenue", "report.hotel:view"),
        ("hotel-day-end", "report.hotel:view"),
        ("hotel-revenue-mgmt", "report.hotel:view"),
        ("hotel-pickup", "report.hotel:view"),
        ("cash-threshold", "report.official:view"),
        ("official-cash", "report.official:view"),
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

    /// <summary>
    /// Dışa aktarım (Spec 047): report.export:run + istenen raporun kendi yetkisi. İş arka planda üretilir; durum ve indirme yalnız isteyene açıktır.
    /// </summary>
    private static void MapExports(RouteGroupBuilder exports)
    {
        exports.MapPost("/", async (
            ExportRequest body, IRequestContext request, ReportCatalog catalog, IPermissionChecker permissions,
            ICommandHandler<RequestExportCommand, Guid> handler, CancellationToken ct) =>
        {
            if (!Enum.TryParse<ExportFormat>(body.Format, true, out var format) || !Enum.IsDefined(format))
            {
                return ResultHttpExtensions.Problem(ReportingErrors.InvalidFormat);
            }

            var definition = catalog.Find(body.ReportCode);
            if (definition is null)
            {
                return ResultHttpExtensions.Problem(ReportingErrors.ReportNotFound);
            }

            if (!await permissions.HasPermission(request.TenantId, request.UserId, definition.Permission, ct))
            {
                return ResultHttpExtensions.Problem(PermissionEndpointFilter.Forbidden);
            }

            return await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestExportCommand(request.TenantId, body.RequestId, body.ReportCode, body.From, body.To, format, audit), ct))
                .ToHttp(id => Results.Accepted($"/api/v1/reports/exports/{id}", new CreatedId(id))));
        })
            .RequirePermission("report.export:run")
            .Produces<CreatedId>(StatusCodes.Status202Accepted)
            .ProducesCommandProblems();

        exports.MapGet("/{jobId:guid}", async (Guid jobId, IRequestContext request, IQueryHandler<GetExportQuery, Result<ExportJobView>> handler, CancellationToken ct) =>
            (await handler.Handle(new GetExportQuery(request.TenantId, request.UserId, jobId), ct)).ToHttp(Results.Ok))
            .RequirePermission("report.export:run")
            .Produces<ExportJobView>(StatusCodes.Status200OK)
            .ProducesCommandProblems();

        exports.MapGet("/{jobId:guid}/download", async (Guid jobId, IRequestContext request, ICommandHandler<DownloadExportCommand, ExportFile> handler, CancellationToken ct) =>
            await WithReason("REPORT_DOWNLOAD", request, async audit =>
                (await handler.Handle(new DownloadExportCommand(request.TenantId, jobId, audit), ct)).ToHttp(f => Results.File(f.Content, f.ContentType, f.FileName))))
            .RequirePermission("report.export:run")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ProducesCommandProblems();
    }

    private static async Task<IResult> WithReason(string? reason, IRequestContext request, Func<AuditContext, Task<IResult>> action)
    {
        var code = ReasonCode.Create(reason);
        return code.IsFailure ? ResultHttpExtensions.Problem(code.Error) : await action(request.Audit(code.Value));
    }
}
