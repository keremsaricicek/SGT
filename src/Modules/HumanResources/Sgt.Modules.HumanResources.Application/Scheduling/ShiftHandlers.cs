using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Scheduling;

/// <summary>RequestId vardiya kimliğidir (idempotency).</summary>
public sealed record PlanShiftCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Area, AuditContext Audit);

public sealed class PlanShiftHandler(IEmployeeRepository employees, IShiftRepository shifts, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<PlanShiftCommand, Guid>
{
    public async Task<Result<Guid>> Handle(PlanShiftCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await shifts.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.StartsAt, command.EndsAt, command.Area) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var shift = ShiftAssignment.Plan(command.RequestId, employee, command.StartsAt, command.EndsAt, command.Area, command.Audit, at);
        if (shift.IsFailure)
        {
            return shift.Error;
        }

        if (await shifts.HasOverlap(command.TenantId, employee.Id, shift.Value.StartsAt, shift.Value.EndsAt, null, ct))
        {
            return HrErrors.ShiftOverlap;
        }

        shifts.Add(shift.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, at, shift.Value.Id, "ShiftPlanned", shift.Value.Area));
        await unitOfWork.Commit(ct);
        return shift.Value.Id;
    }
}

public sealed record CancelShiftCommand(TenantId TenantId, Guid ShiftId, AuditContext Audit);

public sealed class CancelShiftHandler(IEmployeeRepository employees, IShiftRepository shifts, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CancelShiftCommand>
{
    public async Task<Result> Handle(CancelShiftCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        var employee = shift is null ? null : await employees.Get(command.TenantId, shift.EmployeeId, ct);
        if (shift is null || employee is null)
        {
            return HrErrors.ShiftNotFound;
        }

        var result = shift.Cancel();
        if (result.IsFailure)
        {
            return result;
        }

        shifts.SaveCancel(shift);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, shift.Id, "ShiftCancelled"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ShiftView(Guid Id, Guid EmployeeId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Area, string Status);

/// <summary>Aralık en çok 62 gün; imleç = "ticks.id" (başlangıç, kimlik).</summary>
public sealed record ListShiftsQuery(TenantId TenantId, EmployeeId? EmployeeId, DateTimeOffset From, DateTimeOffset To, string? Cursor, int Limit);

public sealed class ListShiftsHandler(IShiftRepository shifts) : IQueryHandler<ListShiftsQuery, Result<Page<ShiftView>>>
{
    public async Task<Result<Page<ShiftView>>> Handle(ListShiftsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid || query.To <= query.From || query.To - query.From > TimeSpan.FromDays(62))
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await shifts.List(query.TenantId, new ShiftPageRequest(query.EmployeeId, query.From, query.To, at, id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new Page<ShiftView>(
            items.Select(s => new ShiftView(s.Id, s.EmployeeId.Value, s.StartsAt, s.EndsAt, s.Area, s.Status.ToString())).ToList(),
            rows.Count > limit ? Cursors.Encode(items[^1].StartsAt, items[^1].Id) : null);
    }
}
