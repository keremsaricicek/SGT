using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Payroll;

public sealed record AdvanceView(Guid Id, Guid EmployeeId, string Currency, decimal Amount, int Installments, int FirstYear, int FirstMonth, string Status, Guid RequestedBy, Guid? DecidedBy)
{
    public static AdvanceView From(Advance a) =>
        new(a.Id, a.EmployeeId.Value, a.Currency, a.Amount, a.Installments, a.FirstYear, a.FirstMonth, a.Status.ToString(), a.RequestAudit.Actor.Value, a.Decision.DecidedBy?.Value);
}

/// <summary>RequestId avans kimliğidir (idempotency). Talep anında güncel sözleşme ve onaylı oranlarla tavan denetlenir; onayda yeniden denetlenir.</summary>
public sealed record RequestAdvanceCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, decimal Amount, int Installments, int FirstYear, int FirstMonth, AuditContext Audit);

public sealed class RequestAdvanceHandler(IEmployeeRepository employees, IPayrollRatesRepository rates, IAdvanceRepository advances, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestAdvanceCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestAdvanceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await advances.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.Amount, command.Installments, command.FirstYear, command.FirstMonth) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        await advances.LockEmployee(command.TenantId, employee.Id, ct);
        var today = clock.LocalToday();
        var at = clock.UtcNow;
        var contract = await employees.CurrentContract(command.TenantId, employee.Id, today, ct);
        var outstanding = await advances.Outstanding(command.TenantId, employee.Id, contract?.Currency ?? string.Empty, null, ct);
        var active = await rates.Active(command.TenantId, ct);
        var advance = Advance.Open(command.RequestId, employee, contract, active, command.Amount, outstanding, command.Installments, command.FirstYear, command.FirstMonth, today, command.Audit, at);
        if (advance.IsFailure)
        {
            return advance.Error;
        }

        advances.Add(advance.Value);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Advance", advance.Value.Id, "Requested", $"{employee.Number.Value} {advance.Value.Amount} {advance.Value.Currency}"));
        await unitOfWork.Commit(ct);
        return advance.Value.Id;
    }
}

public sealed record DecideAdvanceCommand(TenantId TenantId, Guid AdvanceId, bool Approve, AuditContext Audit);

public sealed class DecideAdvanceHandler(IEmployeeRepository employees, IPayrollRatesRepository rates, IAdvanceRepository advances, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideAdvanceCommand>
{
    public async Task<Result> Handle(DecideAdvanceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var advance = await advances.Get(command.TenantId, command.AdvanceId, ct);
        var employee = advance is null ? null : await employees.Get(command.TenantId, advance.EmployeeId, ct);
        if (advance is null || employee is null)
        {
            return HrErrors.AdvanceNotFound;
        }

        var allowed = advance.CanDecide(command.Audit.Actor);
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

            await advances.LockEmployee(command.TenantId, employee.Id, ct);
            var limit = await CheckLimit(command.TenantId, employee, advance, ct);
            if (limit.IsFailure)
            {
                return limit;
            }
        }

        var at = clock.UtcNow;
        var decided = advance.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        advances.SaveDecision(advance);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Advance", advance.Id, Pay.Verb(command.Approve), employee.Number.Value));
        if (command.Approve)
        {
            outbox.Add(new StaffAdvanceApprovedV1(
                DeterministicEventId.For(command.TenantId, advance.Id, "StaffAdvanceApproved"), command.Audit.CorrelationId, at, command.TenantId, command.Audit, advance.Id, employee.Number.Value, advance.Currency, advance.Amount, advance.Installments));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }

    private async Task<Result> CheckLimit(TenantId tenantId, Employee employee, Advance advance, CancellationToken ct)
    {
        var contract = await employees.CurrentContract(tenantId, employee.Id, clock.LocalToday(), ct);
        var active = await rates.Active(tenantId, ct);
        if (active is null)
        {
            return HrErrors.RatesNotConfigured;
        }

        if (contract is null || contract.Currency != advance.Currency)
        {
            return HrErrors.NoContract;
        }

        return Advance.LimitCheck(contract, active, advance.Amount, await advances.Outstanding(tenantId, employee.Id, contract.Currency, advance.Id, ct));
    }
}

public sealed record ListAdvancesQuery(TenantId TenantId, DecisionStatus? Status, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListAdvancesHandler(IAdvanceRepository advances) : IQueryHandler<ListAdvancesQuery, Result<Page<AdvanceView>>>
{
    public async Task<Result<Page<AdvanceView>>> Handle(ListAdvancesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await advances.List(query.TenantId, new DecisionPageRequest(query.Status, query.EmployeeId, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, AdvanceView.From, r => (r.RequestedAt, r.Id));
    }
}

public sealed record DeductionView(Guid Id, Guid EmployeeId, string Currency, decimal Amount, int Year, int Month, string Label, string Status, Guid RequestedBy, Guid? DecidedBy)
{
    public static DeductionView From(Deduction d) =>
        new(d.Id, d.EmployeeId.Value, d.Currency, d.Amount, d.Year, d.Month, d.Label, d.Status.ToString(), d.RequestAudit.Actor.Value, d.Decision.DecidedBy?.Value);
}

/// <summary>RequestId kesinti kimliğidir (idempotency). Etiket kısa ve kişisel/sağlık verisi içermeyen bir metindir.</summary>
public sealed record RequestDeductionCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, string Currency, decimal Amount, int Year, int Month, string Label, AuditContext Audit);

public sealed class RequestDeductionHandler(IEmployeeRepository employees, IDeductionRepository deductions, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestDeductionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestDeductionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await deductions.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.Currency ?? string.Empty, command.Amount, command.Year, command.Month, command.Label ?? string.Empty) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var deduction = Deduction.Open(command.RequestId, employee, command.Currency, command.Amount, command.Year, command.Month, command.Label, command.Audit, at);
        if (deduction.IsFailure)
        {
            return deduction.Error;
        }

        deductions.Add(deduction.Value);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Deduction", deduction.Value.Id, "Requested", $"{employee.Number.Value} {deduction.Value.Amount} {deduction.Value.Currency}"));
        await unitOfWork.Commit(ct);
        return deduction.Value.Id;
    }
}

public sealed record DecideDeductionCommand(TenantId TenantId, Guid DeductionId, bool Approve, AuditContext Audit);

public sealed class DecideDeductionHandler(IEmployeeRepository employees, IDeductionRepository deductions, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideDeductionCommand>
{
    public async Task<Result> Handle(DecideDeductionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var deduction = await deductions.Get(command.TenantId, command.DeductionId, ct);
        var employee = deduction is null ? null : await employees.Get(command.TenantId, deduction.EmployeeId, ct);
        if (deduction is null || employee is null)
        {
            return HrErrors.DeductionNotFound;
        }

        var allowed = deduction.CanDecide(command.Audit.Actor);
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

        var at = clock.UtcNow;
        var decided = deduction.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        deductions.SaveDecision(deduction);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Deduction", deduction.Id, Pay.Verb(command.Approve), employee.Number.Value));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListDeductionsQuery(TenantId TenantId, DecisionStatus? Status, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListDeductionsHandler(IDeductionRepository deductions) : IQueryHandler<ListDeductionsQuery, Result<Page<DeductionView>>>
{
    public async Task<Result<Page<DeductionView>>> Handle(ListDeductionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await deductions.List(query.TenantId, new DecisionPageRequest(query.Status, query.EmployeeId, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, DeductionView.From, r => (r.RequestedAt, r.Id));
    }
}
