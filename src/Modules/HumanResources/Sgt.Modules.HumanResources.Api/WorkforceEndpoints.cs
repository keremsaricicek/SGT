using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Attendance;
using Sgt.Modules.HumanResources.Application.Leave;
using Sgt.Modules.HumanResources.Application.Scheduling;
using Sgt.Modules.HumanResources.Domain;
using static Sgt.Modules.HumanResources.Api.ApiSupport;

namespace Sgt.Modules.HumanResources.Api;

public sealed record PlanShiftRequest(Guid RequestId, Guid EmployeeId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Area, string ReasonCode);

/// <summary>Kart numarası kişisel veri sayılır (şifreli saklanır, loglanmaz).</summary>
public sealed record AssignCardRequest(string CardNumber, string ReasonCode);

/// <summary>Kart numarası boşsa terminaldeki okuyucudan okunur. Direction boşsa sıradaki yön yazılır. RequestId terminal tekrarında idempotency sağlar.</summary>
public sealed record ClockRequest(Guid RequestId, string? CardNumber, string? Direction, string ReasonCode);

public sealed record CorrectAttendanceRequest(Guid RequestId, Guid EmployeeId, string Direction, DateTimeOffset At, string ReasonCode);

/// <summary>Sağlık verisi (tanı vb.) yazmayın; yalnız tür ve tarih.</summary>
public sealed record RequestLeaveRequest(Guid RequestId, Guid EmployeeId, string Kind, DateOnly StartDate, DateOnly EndDate, string ReasonCode);

public sealed record DecisionRequest(bool Approve, string ReasonCode);

public sealed record RequestOvertimeRequest(Guid RequestId, Guid EmployeeId, DateOnly WorkDate, int Minutes, string ReasonCode);

public static partial class HumanResourcesEndpoints
{
    private static bool TryStatus(string? status, out DecisionStatus? parsed)
    {
        parsed = null;
        if (status is null)
        {
            return true;
        }

        if (TryEnum<DecisionStatus>(status, out var value))
        {
            parsed = value;
            return true;
        }

        return false;
    }

    private static void MapWorkforce(RouteGroupBuilder api)
    {
        api.MapPost("/shifts", async (PlanShiftRequest body, IRequestContext request, ICommandHandler<PlanShiftCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new PlanShiftCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), body.StartsAt, body.EndsAt, body.Area, audit), ct))
                .ToHttp(id => Created(id, "shifts"))))
            .RequirePermission("hr.shifts:plan").ProducesCreatedCommand();

        api.MapPost("/shifts/{shiftId:guid}/cancel", async (Guid shiftId, HrReasonRequest body, IRequestContext request, ICommandHandler<CancelShiftCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new CancelShiftCommand(request.TenantId, shiftId, audit), ct)).ToHttp()))
            .RequirePermission("hr.shifts:plan").ProducesNoContentCommand();

        api.MapGet("/shifts", async (DateTimeOffset from, DateTimeOffset to, Guid? employeeId, string? cursor, int? limit, IRequestContext request,
            IQueryHandler<ListShiftsQuery, Result<Page<ShiftView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListShiftsQuery(request.TenantId, employeeId is { } e ? new EmployeeId(e) : null, from, to, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.shifts:view").Produces<Page<ShiftView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/employees/{employeeId:guid}/card", async (Guid employeeId, AssignCardRequest body, IRequestContext request, ICommandHandler<AssignStaffCardCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new AssignStaffCardCommand(request.TenantId, new EmployeeId(employeeId), body.CardNumber, audit), ct)).ToHttp(id => Created(id, "cards"))))
            .RequirePermission("hr.employees:assign_card").ProducesCreatedCommand();

        api.MapPost("/employees/{employeeId:guid}/card/cancel", async (Guid employeeId, HrReasonRequest body, IRequestContext request, ICommandHandler<CancelStaffCardCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new CancelStaffCardCommand(request.TenantId, new EmployeeId(employeeId), audit), ct)).ToHttp()))
            .RequirePermission("hr.employees:assign_card").ProducesNoContentCommand();

        api.MapPost("/attendance/clock", async (ClockRequest body, IRequestContext request, ICommandHandler<ClockByCardCommand, AttendanceResult> handler, CancellationToken ct) =>
        {
            AttendanceDirection? direction = null;
            if (body.Direction is not null)
            {
                if (!TryEnum<AttendanceDirection>(body.Direction, out var d))
                {
                    return Invalid("Direction");
                }

                direction = d;
            }

            return await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new ClockByCardCommand(request.TenantId, body.RequestId, body.CardNumber, direction, audit), ct)).ToHttp(Results.Ok));
        })
            .RequirePermission("hr.attendance:clock").Produces<AttendanceResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/attendance/corrections", async (CorrectAttendanceRequest body, IRequestContext request, ICommandHandler<CorrectAttendanceCommand, AttendanceResult> handler, CancellationToken ct) =>
            !TryEnum<AttendanceDirection>(body.Direction, out var direction) ? Invalid("Direction")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new CorrectAttendanceCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), direction, body.At, audit), ct)).ToHttp(Results.Ok)))
            .RequirePermission("hr.attendance:correct").Produces<AttendanceResult>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapGet("/attendance", async (DateTimeOffset from, DateTimeOffset to, Guid? employeeId, string? cursor, int? limit, IRequestContext request,
            IQueryHandler<ListAttendanceQuery, Result<Page<AttendanceView>>> handler, CancellationToken ct) =>
            (await handler.Handle(new ListAttendanceQuery(request.TenantId, employeeId is { } e ? new EmployeeId(e) : null, from, to, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.attendance:view").Produces<Page<AttendanceView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        MapLeaveAndOvertime(api);
    }

    private static void MapLeaveAndOvertime(RouteGroupBuilder api)
    {
        api.MapPost("/leaves", async (RequestLeaveRequest body, IRequestContext request, ICommandHandler<RequestLeaveCommand, Guid> handler, CancellationToken ct) =>
            !TryEnum<LeaveKind>(body.Kind, out var kind) ? Invalid("Kind")
            : await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestLeaveCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), kind, body.StartDate, body.EndDate, audit), ct))
                .ToHttp(id => Created(id, "leaves"))))
            .RequirePermission("hr.leave:request").ProducesCreatedCommand();

        api.MapPost("/leaves/{requestId:guid}/decision", async (Guid requestId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideLeaveCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideLeaveCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.leave:approve").ProducesNoContentCommand();

        api.MapGet("/leaves", async (string? status, Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListLeavesQuery, Result<Page<LeaveView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListLeavesQuery(request.TenantId, parsed, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.leave:view").Produces<Page<LeaveView>>(StatusCodes.Status200OK).ProducesCommandProblems();

        api.MapPost("/overtime", async (RequestOvertimeRequest body, IRequestContext request, ICommandHandler<RequestOvertimeCommand, Guid> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit =>
                (await handler.Handle(new RequestOvertimeCommand(request.TenantId, body.RequestId, new EmployeeId(body.EmployeeId), body.WorkDate, body.Minutes, audit), ct))
                .ToHttp(id => Created(id, "overtime"))))
            .RequirePermission("hr.overtime:request").ProducesCreatedCommand();

        api.MapPost("/overtime/{requestId:guid}/decision", async (Guid requestId, DecisionRequest body, IRequestContext request, ICommandHandler<DecideOvertimeCommand> handler, CancellationToken ct) =>
            await WithReason(body.ReasonCode, request, async audit => (await handler.Handle(new DecideOvertimeCommand(request.TenantId, requestId, body.Approve, audit), ct)).ToHttp()))
            .RequirePermission("hr.overtime:approve").ProducesNoContentCommand();

        api.MapGet("/overtime", async (string? status, Guid? employeeId, string? cursor, int? limit, IRequestContext request, IQueryHandler<ListOvertimeQuery, Result<Page<OvertimeView>>> handler, CancellationToken ct) =>
            !TryStatus(status, out var parsed) ? Invalid("status")
            : (await handler.Handle(new ListOvertimeQuery(request.TenantId, parsed, employeeId is { } e ? new EmployeeId(e) : null, cursor, limit ?? 50), ct)).ToHttp(Results.Ok))
            .RequirePermission("hr.overtime:view").Produces<Page<OvertimeView>>(StatusCodes.Status200OK).ProducesCommandProblems();
    }
}
