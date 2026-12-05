using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Payroll;
using Sgt.Modules.HumanResources.Domain;
using static Sgt.Modules.HumanResources.Api.ApiSupport;

namespace Sgt.Modules.HumanResources.Api;

/// <summary>Vergi/SGK oranları sahibin kararına kadar sabit değildir; burada önerilir ve ikinci kişi onaylar.</summary>
public sealed record ProposeRatesRequest(
    Guid RequestId, decimal OvertimeMultiplier, decimal IncomeTaxPercent, decimal EmployeeSocialPercent, decimal EmployerSocialPercent, decimal MonthlyHoursDivisor, bool TroncTaxable,
    decimal MaxAdvancePercent, string ReasonCode);

public sealed record RequestAdvanceRequest(Guid RequestId, Guid EmployeeId, decimal Amount, int Installments, int FirstYear, int FirstMonth, string ReasonCode);

/// <summary>Etiket kısa bir metindir; kişisel veya sağlık verisi yazmayın.</summary>
public sealed record RequestDeductionRequest(Guid RequestId, Guid EmployeeId, string Currency, decimal Amount, int Year, int Month, string Label, string ReasonCode);

public sealed record TroncParticipantRequest(Guid EmployeeId, decimal Weight);

public sealed record CreateTroncRequest(Guid RequestId, DateOnly BusinessDate, string Currency, decimal Total, IReadOnlyList<TroncParticipantRequest> Participants, string ReasonCode);

/// <summary>Onaylı avans/kesintinin bordro dışına alınması talebi. Kind: Advance | Deduction.</summary>
public sealed record RequestCancellationRequest(Guid RequestId, string Kind, Guid ItemId, string ReasonCode);

public sealed record CreatePayrollRunRequest(Guid RequestId, int Year, int Month, string ReasonCode);

public static partial class HumanResourcesEndpoints
{
    private static void MapPayroll(RouteGroupBuilder api)
    {
        MapRates(api);
        MapAdvancesAndDeductions(api);
        MapTronc(api);
        MapCancellations(api);
        MapRuns(api);
    }

    private static void MapRates(RouteGroupBuilder api)
    {
        api.MapPost("/payroll/rates", async (ProposeRatesRequest body, IRequestContext request, ICommandHandler<ProposePayrollRatesCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ProposePayrollRatesCommand(
                    request.TenantId, body.RequestId,
                    new RatesData(body.OvertimeMultiplier, body.IncomeTaxPercent, body.EmployeeSocialPercent, body.EmployerSocialPercent, body.MonthlyHoursDivisor, body.TroncTaxable, body.MaxAdvancePercent), audit), ct))
                .ToHttp(id => Created(id, "payroll/rates"))))
            .RequirePermission("hr.payroll_rates:propose").ProducesCreatedCommand();

        api.MapPost("/payroll/rates/{ratesId:guid}/decision", async (Guid ratesId, DecisionRequest body, IRequestContext request, ICommandHandler<DecidePayrollRatesCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecidePayrollRatesCommand(request.TenantId, ratesId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.payroll_rates:approve").ProducesNoContentCommand();

        api.MapGet("/payroll/rates/active", async (IRequestContext request, IQueryHandler<GetActiveRatesQuery, RatesView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetActiveRatesQuery(request.TenantId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(HrErrors.RatesNotConfigured))
            .RequirePermission("hr.payroll_rates:view").Produces<RatesView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status409Conflict).ProducesQueryProblems();

        api.MapGet("/payroll/rates", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListPayrollRatesQuery, Result<Page<RatesView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListPayrollRatesQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.payroll_rates:view").Produces<Page<RatesView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapAdvancesAndDeductions(RouteGroupBuilder api)
    {
        api.MapPost("/advances", async (RequestAdvanceRequest body, IRequestContext request, ICommandHandler<RequestAdvanceCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestAdvanceCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), body.Amount, body.Installments, body.FirstYear, body.FirstMonth, audit), ct))
                .ToHttp(id => Created(id, "advances"))))
            .RequirePermission("hr.advances:request").ProducesCreatedCommand();

        api.MapPost("/advances/{advanceId:guid}/decision", async (Guid advanceId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideAdvanceCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideAdvanceCommand(request.TenantId, advanceId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.advances:approve").ProducesNoContentCommand();

        api.MapGet("/advances", async (string? status, Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListAdvancesQuery, Result<Page<AdvanceView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListAdvancesQuery(request.TenantId, parsed, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.advances:view").Produces<Page<AdvanceView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/deductions", async (RequestDeductionRequest body, IRequestContext request, ICommandHandler<RequestDeductionCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestDeductionCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), body.Currency, body.Amount, body.Year, body.Month, body.Label, audit), ct))
                .ToHttp(id => Created(id, "deductions"))))
            .RequirePermission("hr.deductions:request").ProducesCreatedCommand();

        api.MapPost("/deductions/{deductionId:guid}/decision", async (Guid deductionId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideDeductionCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideDeductionCommand(request.TenantId, deductionId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.deductions:approve").ProducesNoContentCommand();

        api.MapGet("/deductions", async (string? status, Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListDeductionsQuery, Result<Page<DeductionView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListDeductionsQuery(request.TenantId, parsed, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.deductions:view").Produces<Page<DeductionView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapTronc(RouteGroupBuilder api)
    {
        api.MapPost("/tronc", async (CreateTroncRequest body, IRequestContext request, ICommandHandler<CreateTroncCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CreateTroncCommand(
                    request.TenantId, body.RequestId, body.BusinessDate, body.Currency, body.Total,
                    (body.Participants ?? []).Select(p => new TroncParticipant(new EmployeeId(p.EmployeeId), p.Weight)).ToList(), audit), ct))
                .ToHttp(id => Created(id, "tronc"))))
            .RequirePermission("hr.tronc:create").ProducesCreatedCommand();

        api.MapPost("/tronc/{poolId:guid}/decision", async (Guid poolId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideTroncCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideTroncCommand(request.TenantId, poolId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.tronc:approve").ProducesNoContentCommand();

        api.MapGet("/tronc/{poolId:guid}", async (Guid poolId, IRequestContext request, IQueryHandler<GetTroncQuery, TroncView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetTroncQuery(request.TenantId, poolId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(HrErrors.TroncNotFound))
            .RequirePermission("hr.tronc:view").Produces<TroncView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapGet("/tronc", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListTroncQuery, Result<Page<TroncView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListTroncQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.tronc:view").Produces<Page<TroncView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapCancellations(RouteGroupBuilder api)
    {
        api.MapPost("/payroll/cancellations", async (RequestCancellationRequest body, IRequestContext request, ICommandHandler<RequestCancellationCommand, Guid> handler, CancellationToken ct) =>
            !Enum.TryParse<PayrollItemKind>(body.Kind, true, out var kind) || !Enum.IsDefined(kind) ? Invalid("kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestCancellationCommand(request.TenantId, body.RequestId, kind, body.ItemId, audit), ct)).ToHttp(id => Created(id, "payroll/cancellations"))))
            .RequirePermission("hr.payroll_cancellations:request").ProducesCreatedCommand();

        api.MapPost("/payroll/cancellations/{cancellationId:guid}/decision", async (Guid cancellationId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideCancellationCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideCancellationCommand(request.TenantId, cancellationId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.payroll_cancellations:approve").ProducesNoContentCommand();

        api.MapGet("/payroll/cancellations", async (string? status, Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListCancellationsQuery, Result<Page<CancellationView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListCancellationsQuery(request.TenantId, parsed, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.payroll_cancellations:view").Produces<Page<CancellationView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }

    private static void MapRuns(RouteGroupBuilder api)
    {
        api.MapPost("/payroll/runs", async (CreatePayrollRunRequest body, IRequestContext request, ICommandHandler<CreatePayrollRunCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CreatePayrollRunCommand(request.TenantId, body.RequestId, body.Year, body.Month, audit), ct)).ToHttp(id => Created(id, "payroll/runs"))))
            .RequirePermission("hr.payroll:create").ProducesCreatedCommand();

        api.MapPost("/payroll/runs/{runId:guid}/decision", async (Guid runId, DecisionRequest body, IRequestContext request, ICommandHandler<DecidePayrollRunCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecidePayrollRunCommand(request.TenantId, runId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.payroll:approve").ProducesNoContentCommand();

        api.MapPost("/payroll/runs/{runId:guid}/pay", async (Guid runId, HrReasonRequest body, IRequestContext request, ICommandHandler<PayPayrollRunCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new PayPayrollRunCommand(request.TenantId, runId, audit), ct)).ToHttp()))
            .RequirePermission("hr.payroll:pay").ProducesNoContentCommand();

        api.MapGet("/payroll/runs/{runId:guid}", async (Guid runId, IRequestContext request, IQueryHandler<GetPayrollRunQuery, PayrollRunView?> handler, CancellationToken ct) =>
            await handler.Handle(new GetPayrollRunQuery(request.TenantId, runId), ct) is { } view ? Results.Ok(view) : ResultHttpExtensions.Problem(HrErrors.PayrollRunNotFound))
            .RequirePermission("hr.payroll:view").Produces<PayrollRunView>(StatusCodes.Status200OK).ProducesProblem(StatusCodes.Status404NotFound).ProducesQueryProblems();

        api.MapGet("/payroll/runs/{runId:guid}/lines", async (Guid runId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListPayrollLinesQuery, Result<Page<PayrollLineView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListPayrollLinesQuery(request.TenantId, runId, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.payroll:view").Produces<Page<PayrollLineView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapGet("/payroll/runs", async (string? status, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListPayrollRunsQuery, Result<Page<PayrollRunView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListPayrollRunsQuery(request.TenantId, parsed, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.payroll:view").Produces<Page<PayrollRunView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }
}
