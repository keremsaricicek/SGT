using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Casino;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Domain;
using static Sgt.Modules.HumanResources.Api.ApiSupport;

namespace Sgt.Modules.HumanResources.Api;

/// <summary>PlayerId boşsa eşleşme çözülür. Etkin oyun yasağı varken mevcut bağ değiştirilemez.</summary>
public sealed record LinkPlayerRequest(Guid? PlayerId, string ReasonCode);

/// <summary>Gerekçe kısa olmalı (3-200); kişisel/sağlık verisi yazmayın.</summary>
public sealed record AddGamingBanRequest(Guid RequestId, string Reason, string ReasonCode);

/// <summary>Kimlik numarası şifreli saklanır, yalnız maskeli döner. Gerekçeye kişisel/sağlık verisi yazmayın.</summary>
public sealed record AddBlacklistRequest(Guid RequestId, string DocumentType, string DocumentNumber, string FirstName, string LastName, string Reason, string ReasonCode);

/// <summary>Personel veya aday için (tam biri).</summary>
public sealed record RecordBackgroundCheckRequest(Guid RequestId, Guid? EmployeeId, Guid? CandidateId, string Kind, string Result, DateOnly? ValidUntil, string ReasonCode);

/// <summary>Yorum kısa tutulur (en çok 500); kişisel/sağlık verisi yazmayın.</summary>
public sealed record RecordPerformanceRequest(Guid RequestId, Guid EmployeeId, DateOnly PeriodStart, DateOnly PeriodEnd, int Score, string? Comment, string ReasonCode);

/// <summary>Açıklama kısa tutulur (3-500); kişisel/sağlık verisi yazmayın.</summary>
public sealed record RecordDisciplineRequest(Guid RequestId, Guid EmployeeId, string Kind, DateOnly Date, string Description, string ReasonCode);

/// <summary>İletişim kişisel veridir (şifreli saklanır).</summary>
public sealed record AddCandidateRequest(Guid RequestId, string FirstName, string LastName, string? Contact, string Position, string ReasonCode);

public sealed record MoveCandidateRequest(string Stage, string ReasonCode);

/// <summary>RequestId yeni personelin kimliğidir. Yalnız teklif aşamasındaki aday işe alınır.</summary>
public sealed record HireCandidateRequest(
    Guid RequestId, string FirstName, string LastName, DateOnly BirthDate, string Nationality, string DocumentType, string DocumentNumber, string? Phone,
    DateOnly HireDate, ContractRequest Contract, string ReasonCode);

public static partial class HumanResourcesEndpoints
{
    private static void MapCasino(RouteGroupBuilder api)
    {
        MapControl(api);
        MapDevelopment(api);
        MapRecruitment(api);
    }

    private static void MapControl(RouteGroupBuilder api)
    {
        api.MapPost("/employees/{employeeId:guid}/link-player", async (Guid employeeId, LinkPlayerRequest body, IRequestContext request, ICommandHandler<LinkPlayerCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new LinkPlayerCommand(request.TenantId, new EmployeeId(employeeId), body.PlayerId, audit), ct)).ToHttp()))
            .RequirePermission("hr.employees:link_player").ProducesNoContentCommand();

        api.MapPost("/employees/{employeeId:guid}/gaming-ban", async (Guid employeeId, AddGamingBanRequest body, IRequestContext request, ICommandHandler<AddGamingBanCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AddGamingBanCommand(request.TenantId, body.RequestId, new EmployeeId(employeeId), body.Reason, audit), ct)).ToHttp(id => Created(id, "gaming-bans"))))
            .RequirePermission("hr.gaming_ban:add").ProducesCreatedCommand();

        api.MapPost("/gaming-bans/{banId:guid}/remove", async (Guid banId, HrReasonRequest body, IRequestContext request, ICommandHandler<RemoveGamingBanCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new RemoveGamingBanCommand(request.TenantId, banId, audit), ct)).ToHttp()))
            .RequirePermission("hr.gaming_ban:remove").ProducesNoContentCommand();

        api.MapGet("/gaming-bans", async (Guid? employeeId, bool? active, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListGamingBansQuery, Result<Page<GamingBanView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListGamingBansQuery(request.TenantId, employeeId is { } e ? new EmployeeId(e) : null, active, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.gaming_ban:view").Produces<Page<GamingBanView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/blacklist", async (AddBlacklistRequest body, IRequestContext request, ICommandHandler<AddBlacklistCommand, Guid> handler, CancellationToken ct) =>
            !TryEnum<IdentityDocumentType>(body.DocumentType, out var type) ? Invalid("DocumentType")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AddBlacklistCommand(request.TenantId, body.RequestId, type, body.DocumentNumber, body.FirstName, body.LastName, body.Reason, audit), ct))
                .ToHttp(id => Created(id, "blacklist"))))
            .RequirePermission("hr.blacklist:add").ProducesCreatedCommand();

        api.MapPost("/blacklist/{entryId:guid}/remove", async (Guid entryId, HrReasonRequest body, IRequestContext request, ICommandHandler<RemoveBlacklistCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new RemoveBlacklistCommand(request.TenantId, entryId, audit), ct)).ToHttp()))
            .RequirePermission("hr.blacklist:remove").ProducesNoContentCommand();

        api.MapGet("/blacklist", async (bool? active, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListBlacklistQuery, Result<Page<BlacklistView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListBlacklistQuery(request.TenantId, active, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.blacklist:view").Produces<Page<BlacklistView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapDevelopment(RouteGroupBuilder api)
    {
        api.MapPost("/background-checks", async (RecordBackgroundCheckRequest body, IRequestContext request, ICommandHandler<RecordBackgroundCheckCommand, Guid> handler, CancellationToken ct) =>
            !TryEnum<BackgroundCheckKind>(body.Kind, out var kind) ? Invalid("Kind")
            : !TryEnum<BackgroundCheckResult>(body.Result, out var result) ? Invalid("Result")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordBackgroundCheckCommand(
                    request.TenantId, body.RequestId, body.EmployeeId is { } e ? new EmployeeId(e) : null, body.CandidateId, kind, result, body.ValidUntil, audit), ct))
                .ToHttp(id => Created(id, "background-checks"))))
            .RequirePermission("hr.background_checks:record").ProducesCreatedCommand();

        api.MapGet("/background-checks", async (Guid? employeeId, Guid? candidateId, string? cursor, int? limit, IRequestContext request,
            IQueryHandler<ListBackgroundChecksQuery, Result<Page<BackgroundCheckView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListBackgroundChecksQuery(request.TenantId, employeeId is { } e ? new EmployeeId(e) : null, candidateId, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.background_checks:view").Produces<Page<BackgroundCheckView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/performance-reviews", async (RecordPerformanceRequest body, IRequestContext request, ICommandHandler<RecordPerformanceCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordPerformanceCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), body.PeriodStart, body.PeriodEnd, body.Score, body.Comment, audit), ct))
                .ToHttp(id => Created(id, "performance-reviews"))))
            .RequirePermission("hr.performance:record").ProducesCreatedCommand();

        api.MapGet("/performance-reviews", async (Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListPerformanceQuery, Result<Page<PerformanceView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListPerformanceQuery(request.TenantId, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.performance:view").Produces<Page<PerformanceView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/discipline-records", async (RecordDisciplineRequest body, IRequestContext request, ICommandHandler<RecordDisciplineCommand, Guid> handler, CancellationToken ct) =>
            !TryEnum<DisciplineKind>(body.Kind, out var kind) ? Invalid("Kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RecordDisciplineCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), kind, body.Date, body.Description, audit), ct))
                .ToHttp(id => Created(id, "discipline-records"))))
            .RequirePermission("hr.discipline:record").ProducesCreatedCommand();

        api.MapGet("/discipline-records", async (Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListDisciplineQuery, Result<Page<DisciplineView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListDisciplineQuery(request.TenantId, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.discipline:view").Produces<Page<DisciplineView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapRecruitment(RouteGroupBuilder api)
    {
        api.MapPost("/recruitment/candidates", async (AddCandidateRequest body, IRequestContext request, ICommandHandler<AddCandidateCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AddCandidateCommand(request.TenantId, body.RequestId, body.FirstName, body.LastName, body.Contact, body.Position, audit), ct))
                .ToHttp(id => Created(id, "recruitment/candidates"))))
            .RequirePermission("hr.recruitment:manage").ProducesCreatedCommand();

        api.MapPost("/recruitment/candidates/{candidateId:guid}/stage", async (Guid candidateId, MoveCandidateRequest body, IRequestContext request, ICommandHandler<MoveCandidateCommand> handler, CancellationToken ct) =>
            !TryEnum<CandidateStage>(body.Stage, out var stage) ? Invalid("Stage")
            : await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new MoveCandidateCommand(request.TenantId, candidateId, stage, audit), ct)).ToHttp()))
            .RequirePermission("hr.recruitment:manage").ProducesNoContentCommand();

        api.MapPost("/recruitment/candidates/{candidateId:guid}/hire", async (Guid candidateId, HireCandidateRequest body, IRequestContext request, ICommandHandler<HireCandidateCommand, EmployeeHired> handler, CancellationToken ct) =>
            !TryEnum<IdentityDocumentType>(body.DocumentType, out var docType) ? Invalid("DocumentType")
            : ToData(body.Contract) is not { } contract ? Invalid("Contract.Kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(
                    new HireCandidateCommand(request.TenantId, body.RequestId, candidateId,
                        new EmployeeDetails(body.FirstName, body.LastName, body.BirthDate, body.Nationality, docType, body.DocumentNumber, body.Phone), body.HireDate, contract, audit), ct))
                .ToHttp(h => Results.Created($"/api/v1/hr/employees/{h.EmployeeId}", h))))
            .RequirePermission("hr.recruitment:hire").Produces<EmployeeHired>(StatusCodes.Status201Created).ProducesCommandProblems();

        api.MapGet("/recruitment/candidates/{candidateId:guid}", async (Guid candidateId, IRequestContext request, IQueryHandler<GetCandidateQuery, CandidateView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetCandidateQuery(request.TenantId, candidateId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(HrErrors.CandidateNotFound))
            .RequirePermission("hr.recruitment:view").Produces<CandidateView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapGet("/recruitment/candidates", async (string? stage, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListCandidatesQuery, Result<Page<CandidateListItem>>> handler, CancellationToken ct) =>
        {
            CandidateStage? parsed = null;
            if (stage is not null)
            {
                if (!TryEnum<CandidateStage>(stage, out var s))
                {
                    return Invalid("stage");
                }

                parsed = s;
            }

            return (await handler.Handle(new ListCandidatesQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok);
        })
            .RequirePermission("hr.recruitment:view").Produces<Page<CandidateListItem>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }
}
