using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.Accounting.Application.Chart;
using Sgt.Modules.Accounting.Application.Journals;
using Sgt.Modules.Accounting.Application.Mapping;
using Sgt.Modules.Accounting.Application.Periods;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Application.Reports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Api;

public sealed record DefineAccountRequest(string Code, string Name, string Kind, string ReasonCode);

public sealed record ReasonRequest(string ReasonCode);

public sealed record JournalLineRequest(string AccountCode, string Currency, string Side, decimal Amount, string? Memo);

/// <summary>Açıklama alanına kişisel/sağlık verisi yazmayın (oyuncu yalnız kimlikle anılır).</summary>
public sealed record PostJournalRequest(Guid JournalId, DateOnly EntryDate, string Description, IReadOnlyList<JournalLineRequest> Lines, string ReasonCode);

public sealed record ReversalRequestBody(Guid RequestId, DateOnly EntryDate, string ReasonCode);

public sealed record DecisionRequest(bool Approve, string ReasonCode);

public sealed record MappingProposalRequest(Guid RequestId, string SourceKey, string DebitAccount, string CreditAccount, decimal? TaxRatePercent, string? TaxAccount, string ReasonCode);

public sealed record ReprocessSuspenseRequest(DateOnly? EntryDate, string ReasonCode, string? Cursor = null);

public sealed record ClosePeriodRequest(Guid RequestId, string ReasonCode);

public sealed record ReopenPeriodRequest(Guid RequestId, string ReasonCode);

public static class AccountingEndpoints
{
    public static IEndpointRouteBuilder MapAccountingEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/accounting").RequireAuthorization(SgtClaims.Policy).WithTags("Accounting");
        MapChart(api);
        MapJournals(api);
        MapMappings(api);
        MapDefaultMappings(api);
        MapSuspenseAndPeriods(api);
        MapPeriodReopenings(api);
        MapReports(api);
        return app;
    }

    private static void MapChart(RouteGroupBuilder api)
    {
        api.MapGet("/accounts", async (string? cursor, bool? activeOnly, int? limit, IRequestContext request, IQueryHandler<ListAccountsQuery, Result<AccountPage>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListAccountsQuery(request.TenantId, cursor, activeOnly ?? false, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.chart:view").Produces<AccountPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/accounts", async (DefineAccountRequest body, IRequestContext request, ICommandHandler<DefineAccountCommand> handler, CancellationToken ct) =>
            !Enum.TryParse<AccountKind>(body.Kind, true, out var kind) || !Enum.IsDefined(kind)
                ? ResultHttpExtensions.Problem(AccountingErrors.InvalidAccountKind)
                : await WithReason(body.ReasonCode, request, async audit =>
                    (await handler.Handle(new DefineAccountCommand(request.TenantId, body.Code, body.Name, kind, audit), ct)).ToHttp()))
            .RequirePermission("accounting.chart:define").ProducesNoContentCommand();

        api.MapPost("/accounts/{code}/deactivate", async (string code, ReasonRequest body, IRequestContext request, ICommandHandler<DeactivateAccountCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DeactivateAccountCommand(request.TenantId, code, audit), ct)).ToHttp()))
            .RequirePermission("accounting.chart:define").ProducesNoContentCommand();

        api.MapPost("/accounts/seed-standard", async (ReasonRequest body, IRequestContext request, ICommandHandler<SeedStandardChartCommand, SeedResult> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new SeedStandardChartCommand(request.TenantId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("accounting.chart:define").Produces<SeedResult>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapJournals(RouteGroupBuilder api)
    {
        api.MapPost("/journals", async (PostJournalRequest body, IRequestContext request, ICommandHandler<PostJournalCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(
                    new PostJournalCommand(request.TenantId, body.JournalId, body.EntryDate, body.Description,
                        (body.Lines ?? []).Select(l => new ManualLine(l.AccountCode, l.Currency, l.Side, l.Amount, l.Memo)).ToList(), audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/accounting/journals/{id}", new CreatedId(id)))))
            .RequirePermission("accounting.journal:post").ProducesCreatedCommand();

        api.MapGet("/journals", async (DateOnly? from, DateOnly? to, string? accountCode, string? cursor, int? limit, IRequestContext request,
            IQueryHandler<ListJournalsQuery, Result<JournalPage>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListJournalsQuery(request.TenantId, from, to, accountCode, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.journal:view").Produces<JournalPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/journals/{journalId:guid}", async (Guid journalId, IRequestContext request, IQueryHandler<GetJournalQuery, JournalView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetJournalQuery(request.TenantId, journalId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(AccountingErrors.JournalNotFound))
            .RequirePermission("accounting.journal:view").Produces<JournalView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapGet("/reversals", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListReversalsQuery, Result<ReversalPage>> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? (await handler.Handle(new ListReversalsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok)
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum."))
            .RequirePermission("accounting.reversal:view").Produces<ReversalPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/journals/{journalId:guid}/reversal-requests", async (Guid journalId, ReversalRequestBody body, IRequestContext request,
            ICommandHandler<RequestReversalCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestReversalCommand(request.TenantId, body.RequestId, journalId, body.EntryDate, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/accounting/reversals/{id}", new CreatedId(id)))))
            .RequirePermission("accounting.reversal:request").ProducesCreatedCommand();

        api.MapPost("/reversals/{requestId:guid}/decision", async (Guid requestId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideReversalCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideReversalCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("accounting.reversal:approve").ProducesNoContentCommand();
    }

    private static void MapMappings(RouteGroupBuilder api)
    {
        api.MapGet("/mappings/source-keys", async (IQueryHandler<ListSourceKeysQuery, IReadOnlyList<SourceKeyInfo>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListSourceKeysQuery(), ct)))
            .RequirePermission("accounting.mapping:view").Produces<IReadOnlyList<SourceKeyInfo>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/mappings", async (IRequestContext request, IQueryHandler<ListActiveMappingsQuery, IReadOnlyList<MappingView>> handler, CancellationToken ct) =>
            Results.Ok(await handler.Handle(new ListActiveMappingsQuery(request.TenantId), ct)))
            .RequirePermission("accounting.mapping:view").Produces<IReadOnlyList<MappingView>>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapGet("/mappings/proposals", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListMappingProposalsQuery, Result<MappingProposalPage>> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? (await handler.Handle(new ListMappingProposalsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok)
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum."))
            .RequirePermission("accounting.mapping:view").Produces<MappingProposalPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/mappings/proposals", async (MappingProposalRequest body, IRequestContext request, ICommandHandler<ProposeMappingCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(
                    new ProposeMappingCommand(request.TenantId, body.RequestId, body.SourceKey, body.DebitAccount, body.CreditAccount, body.TaxRatePercent, body.TaxAccount, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/accounting/mappings/proposals/{id}", new CreatedId(id)))))
            .RequirePermission("accounting.mapping:propose").ProducesCreatedCommand();

        api.MapPost("/mappings/proposals/{proposalId:guid}/decision", async (Guid proposalId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideMappingCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideMappingCommand(request.TenantId, proposalId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("accounting.mapping:approve").ProducesNoContentCommand();
    }

    private static void MapPeriodReopenings(RouteGroupBuilder api)
    {
        api.MapGet("/period-reopenings", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListReopeningsQuery, Result<ReopeningPage>> handler, CancellationToken ct) =>
            ParseStatus(status, out var parsed)
                ? (await handler.Handle(new ListReopeningsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok)
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum."))
            .RequirePermission("accounting.period:view").Produces<ReopeningPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/periods/{year:int}/{month:int}/reopen-requests", async (int year, int month, ReopenPeriodRequest body, IRequestContext request,
            ICommandHandler<RequestPeriodReopeningCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestPeriodReopeningCommand(request.TenantId, body.RequestId, year, month, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/accounting/period-reopenings/{id}", new CreatedId(id)))))
            .RequirePermission("accounting.period:reopen").ProducesCreatedCommand();

        api.MapPost("/period-reopenings/{requestId:guid}/decision", async (Guid requestId, DecisionRequest body, IRequestContext request, ICommandHandler<DecidePeriodReopeningCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecidePeriodReopeningCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("accounting.period:reopen_approve").ProducesNoContentCommand();
    }

    private static void MapDefaultMappings(RouteGroupBuilder api)
    {
        api.MapPost("/mappings/propose-defaults", async (ReasonRequest body, IRequestContext request, ICommandHandler<ApplyDefaultMappingsCommand, DefaultMappingsResult> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new ApplyDefaultMappingsCommand(request.TenantId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("accounting.mapping:propose").Produces<DefaultMappingsResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/mappings/approve-defaults", async (ReasonRequest body, IRequestContext request, ICommandHandler<ApproveDefaultMappingsCommand, ApproveDefaultsResult> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new ApproveDefaultMappingsCommand(request.TenantId, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("accounting.mapping:approve").Produces<ApproveDefaultsResult>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapSuspenseAndPeriods(RouteGroupBuilder api)
    {
        api.MapGet("/suspense", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListSuspenseQuery, Result<SuspensePage>> handler, CancellationToken ct) =>
            status is not null && (!Enum.TryParse<SuspenseStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                ? Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Geçersiz durum.")
                : (await handler.Handle(new ListSuspenseQuery(request.TenantId, status is null ? null : Enum.Parse<SuspenseStatus>(status, true), cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.suspense:view").Produces<SuspensePage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/suspense/reprocess", async (ReprocessSuspenseRequest body, IRequestContext request, ICommandHandler<ReprocessSuspenseCommand, ReprocessSummary> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new ReprocessSuspenseCommand(request.TenantId, body.EntryDate, audit, body.Cursor), ct)).ToHttp(Results.Ok)))
            .RequirePermission("accounting.suspense:reprocess").Produces<ReprocessSummary>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapGet("/periods", async (string? cursor, int? limit, IRequestContext request, IQueryHandler<ListPeriodsQuery, Result<PeriodPage>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListPeriodsQuery(request.TenantId, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.period:view").Produces<PeriodPage>(StatusCodes.Status200OK).ProducesQueryProblems();

        api.MapPost("/periods/{year:int}/{month:int}/close", async (int year, int month, ClosePeriodRequest body, IRequestContext request, ICommandHandler<ClosePeriodCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ClosePeriodCommand(request.TenantId, body.RequestId, year, month, audit), ct))
                .ToHttp(id => Results.Created($"/api/v1/accounting/periods/{id}", new CreatedId(id)))))
            .RequirePermission("accounting.period:close").ProducesCreatedCommand();
    }

    private static void MapReports(RouteGroupBuilder api)
    {
        var reports = api.MapGroup("/reports");
        reports.MapGet("/trial-balance", async (DateOnly from, DateOnly to, IRequestContext request, IQueryHandler<TrialBalanceQuery, Result<TrialBalance>> handler, CancellationToken ct) =>
            (await handler.Handle(new TrialBalanceQuery(request.TenantId, from, to), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.trial_balance:view").Produces<TrialBalance>(StatusCodes.Status200OK).ProducesQueryProblems();

        reports.MapGet("/balance-sheet", async (DateOnly asOf, IRequestContext request, IQueryHandler<BalanceSheetQuery, Result<BalanceSheet>> handler, CancellationToken ct) =>
            (await handler.Handle(new BalanceSheetQuery(request.TenantId, asOf), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.balance_sheet:view").Produces<BalanceSheet>(StatusCodes.Status200OK).ProducesQueryProblems();

        reports.MapGet("/income-statement", async (DateOnly from, DateOnly to, IRequestContext request, IQueryHandler<IncomeStatementQuery, Result<IncomeStatement>> handler, CancellationToken ct) =>
            (await handler.Handle(new IncomeStatementQuery(request.TenantId, from, to), ct)).ToHttp(Results.Ok))
            .RequirePermission("accounting.income_statement:view").Produces<IncomeStatement>(StatusCodes.Status200OK).ProducesQueryProblems();
    }

    private static bool ParseStatus(string? status, out DecisionStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (Enum.TryParse<DecisionStatus>(status, true, out var value) && Enum.IsDefined(value))
        {
            parsed = value;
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
