using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Leave;

/// <summary>RequestId izin talebi kimliğidir (idempotency). Rapor/izin bilgisine sağlık verisi (tanı vb.) yazılmaz; yalnız tür ve tarih.</summary>
public sealed record RequestLeaveCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, LeaveKind Kind, DateOnly StartDate, DateOnly EndDate, AuditContext Audit);

public sealed class RequestLeaveHandler(IEmployeeRepository employees, ILeaveRepository leaves, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestLeaveCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestLeaveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await leaves.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.Kind, command.StartDate, command.EndDate) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var request = LeaveRequest.Open(command.RequestId, employee, command.Kind, command.StartDate, command.EndDate, command.Audit, at);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await leaves.HasOverlap(command.TenantId, employee.Id, command.StartDate, command.EndDate, null, ct))
        {
            return HrErrors.LeaveOverlap;
        }

        leaves.Add(request.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, at, request.Value.Id, "LeaveRequested", command.Kind.ToString()));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecideLeaveCommand(TenantId TenantId, Guid RequestId, bool Approve, AuditContext Audit);

/// <summary>İkinci kişi onaylar/reddeder; isteyen karar veremez. Onayda personel aktifliği ve çakışma yeniden doğrulanır.</summary>
public sealed class DecideLeaveHandler(IEmployeeRepository employees, ILeaveRepository leaves, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideLeaveCommand>
{
    public async Task<Result> Handle(DecideLeaveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await leaves.Get(command.TenantId, command.RequestId, ct);
        var employee = request is null ? null : await employees.Get(command.TenantId, request.EmployeeId, ct);
        if (request is null || employee is null)
        {
            return HrErrors.LeaveNotFound;
        }

        var allowed = request.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve)
        {
            var active = employee.EnsureActive();
            if (active.IsFailure)
            {
                return active;
            }

            if (await leaves.HasOverlap(command.TenantId, employee.Id, request.StartDate, request.EndDate, request.Id, ct))
            {
                return HrErrors.LeaveOverlap;
            }
        }

        var decided = request.Decide(command.Approve, command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        leaves.SaveDecision(request);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, request.Id, command.Approve ? "LeaveApproved" : "LeaveRejected", request.Kind.ToString()));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record LeaveView(Guid Id, Guid EmployeeId, string Kind, DateOnly StartDate, DateOnly EndDate, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record ListLeavesQuery(TenantId TenantId, DecisionStatus? Status, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListLeavesHandler(ILeaveRepository leaves) : IQueryHandler<ListLeavesQuery, Result<Page<LeaveView>>>
{
    public async Task<Result<Page<LeaveView>>> Handle(ListLeavesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await leaves.List(query.TenantId, new LeavePageRequest(query.Status, query.EmployeeId, at, id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new Page<LeaveView>(
            items.Select(r => new LeaveView(r.Id, r.EmployeeId.Value, r.Kind.ToString(), r.StartDate, r.EndDate, r.Status.ToString(), r.RequestAudit.Actor.Value, r.Decision.DecidedBy?.Value)).ToList(),
            rows.Count > limit ? Cursors.Encode(items[^1].RequestedAt, items[^1].Id) : null);
    }
}

public sealed record RequestOvertimeCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, DateOnly WorkDate, int Minutes, AuditContext Audit);

public sealed class RequestOvertimeHandler(IEmployeeRepository employees, IOvertimeRepository overtime, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestOvertimeCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestOvertimeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await overtime.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.WorkDate, command.Minutes) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var request = OvertimeRequest.Open(command.RequestId, employee, command.WorkDate, command.Minutes, clock.LocalToday(), command.Audit, at);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await overtime.ExistsActive(command.TenantId, employee.Id, command.WorkDate, null, ct))
        {
            return HrErrors.OvertimeExists;
        }

        overtime.Add(request.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, at, request.Value.Id, "OvertimeRequested", $"{command.Minutes} dk"));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecideOvertimeCommand(TenantId TenantId, Guid RequestId, bool Approve, AuditContext Audit);

public sealed class DecideOvertimeHandler(IEmployeeRepository employees, IOvertimeRepository overtime, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideOvertimeCommand>
{
    public async Task<Result> Handle(DecideOvertimeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await overtime.Get(command.TenantId, command.RequestId, ct);
        var employee = request is null ? null : await employees.Get(command.TenantId, request.EmployeeId, ct);
        if (request is null || employee is null)
        {
            return HrErrors.OvertimeNotFound;
        }

        var allowed = request.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve)
        {
            var active = employee.EnsureActive();
            if (active.IsFailure)
            {
                return active;
            }
        }

        var decided = request.Decide(command.Approve, command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        overtime.SaveDecision(request);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, request.Id, command.Approve ? "OvertimeApproved" : "OvertimeRejected", $"{request.Minutes} dk"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record OvertimeView(Guid Id, Guid EmployeeId, DateOnly WorkDate, int Minutes, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record ListOvertimeQuery(TenantId TenantId, DecisionStatus? Status, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListOvertimeHandler(IOvertimeRepository overtime) : IQueryHandler<ListOvertimeQuery, Result<Page<OvertimeView>>>
{
    public async Task<Result<Page<OvertimeView>>> Handle(ListOvertimeQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await overtime.List(query.TenantId, new OvertimePageRequest(query.Status, query.EmployeeId, at, id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new Page<OvertimeView>(
            items.Select(r => new OvertimeView(r.Id, r.EmployeeId.Value, r.WorkDate, r.Minutes, r.Status.ToString(), r.RequestAudit.Actor.Value, r.Decision.DecidedBy?.Value)).ToList(),
            rows.Count > limit ? Cursors.Encode(items[^1].RequestedAt, items[^1].Id) : null);
    }
}
