using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Employees;

public sealed record ContractData(string Position, string Department, ContractKind Kind, DateOnly? StartDate, DateOnly? EndDate, string Currency, decimal MonthlyGross);

/// <summary>RequestId istemcinin idempotency anahtarı ve personel kimliğidir.</summary>
public sealed record HireEmployeeCommand(TenantId TenantId, Guid RequestId, EmployeeDetails Details, DateOnly HireDate, ContractData Contract, AuditContext Audit);

public sealed record EmployeeHired(Guid EmployeeId, string EmployeeNumber);

/// <summary>Personel kaydı + ilk sözleşme (Spec 037 KK1–KK3, KK5). Tekrar istek aynı sonucu döner.</summary>
public sealed class HireEmployeeHandler(IEmployeeRepository employees, EmployeeOnboarding onboarding, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<HireEmployeeCommand, EmployeeHired>
{
    public async Task<Result<EmployeeHired>> Handle(HireEmployeeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var today = clock.LocalToday();
        var normalized = command.Details.Normalize(today);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        var id = new EmployeeId(command.RequestId);
        var contractData = command.Contract;
        var existing = await employees.Get(command.TenantId, id, ct);
        if (existing is not null)
        {
            var first = await employees.FirstContract(command.TenantId, id, ct);
            return existing.Details == normalized.Value && existing.HireDate == command.HireDate && first is not null
                && first.IsSameAs(contractData.Position, contractData.Department, contractData.Kind, contractData.StartDate ?? command.HireDate, contractData.EndDate, contractData.Currency, contractData.MonthlyGross)
                ? new EmployeeHired(existing.Id.Value, existing.Number.Value)
                : HrErrors.DuplicateRequestMismatch;
        }

        var added = await onboarding.Add(command.TenantId, command.RequestId, normalized.Value, command.HireDate, contractData, command.Audit, ct);
        if (added.IsFailure)
        {
            return added.Error;
        }

        await unitOfWork.Commit(ct);
        return added.Value;
    }
}

/// <summary>
/// Personel kaydı + ilk sözleşmeyi (kimlik tekilliği ve kara liste kontrolüyle) aynı unit of work'e ekler; commit çağırana aittir.
/// Hem doğrudan işe alım hem adaydan işe alım aynı kuralı kullanır.
/// </summary>
public sealed class EmployeeOnboarding(IEmployeeRepository employees, IHiringGuard guard, IHrOutbox outbox, IClock clock)
{
    public async Task<Result<EmployeeHired>> Add(
        TenantId tenantId, Guid employeeId, EmployeeDetails details, DateOnly hireDate, ContractData contractData, AuditContext audit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(contractData);
        if (await employees.DocumentInUse(tenantId, details.DocumentType, details.DocumentNumber, null, ct))
        {
            return HrErrors.DocumentInUse;
        }

        var allowed = await guard.CanHire(tenantId, details.DocumentType, details.DocumentNumber, ct);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var at = clock.UtcNow;
        var number = EmployeeNumber.FromSequence(await employees.NextSequence(tenantId, ct));
        var hired = Employee.Hire(new EmployeeId(employeeId), tenantId, number, details, hireDate, clock.LocalToday(), audit, at);
        if (hired.IsFailure)
        {
            return hired.Error;
        }

        var contract = EmploymentContract.Create(
            Guid.NewGuid(), hired.Value, contractData.Position, contractData.Department, contractData.Kind, contractData.StartDate ?? hireDate,
            contractData.EndDate, contractData.Currency, contractData.MonthlyGross, audit, at);
        if (contract.IsFailure)
        {
            return contract.Error;
        }

        employees.Add(hired.Value);
        employees.AddContract(contract.Value);
        outbox.Add(Staff.Changed(hired.Value, audit, at, hired.Value.Id.Value, "EmployeeHired"));
        return new EmployeeHired(employeeId, number.Value);
    }
}

public sealed record UpdateEmployeeCommand(TenantId TenantId, EmployeeId EmployeeId, EmployeeDetails Details, AuditContext Audit);

public sealed class UpdateEmployeeHandler(IEmployeeRepository employees, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<UpdateEmployeeCommand>
{
    public async Task<Result> Handle(UpdateEmployeeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var normalized = command.Details.Normalize(clock.LocalToday());
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        if (await employees.DocumentInUse(command.TenantId, normalized.Value.DocumentType, normalized.Value.DocumentNumber, employee.Id, ct))
        {
            return HrErrors.DocumentInUse;
        }

        var updated = employee.UpdateDetails(normalized.Value);
        if (updated.IsFailure)
        {
            return updated;
        }

        employees.Save(employee);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, employee.Id.Value, "EmployeeUpdated"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record TerminateEmployeeCommand(TenantId TenantId, EmployeeId EmployeeId, DateOnly Date, AuditContext Audit);

public sealed class TerminateEmployeeHandler(IEmployeeRepository employees, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<TerminateEmployeeCommand>
{
    public async Task<Result> Handle(TerminateEmployeeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var result = employee.Terminate(command.Date, clock.LocalToday(), clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        employees.Save(employee);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, employee.Id.Value, "EmployeeTerminated", command.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>RequestId sözleşme kimliğidir (idempotency).</summary>
public sealed record DefineContractCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, ContractData Contract, AuditContext Audit);

public sealed class DefineContractHandler(IEmployeeRepository employees, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DefineContractCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineContractCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var c = command.Contract;
        var start = c.StartDate ?? clock.LocalToday();
        var history = await employees.Contracts(command.TenantId, employee.Id, 200, ct);
        if (history.FirstOrDefault(h => h.Id == command.RequestId) is { } same)
        {
            return same.IsSameAs(c.Position, c.Department, c.Kind, start, c.EndDate, c.Currency, c.MonthlyGross) ? same.Id : HrErrors.DuplicateRequestMismatch;
        }

        var contract = EmploymentContract.Create(command.RequestId, employee, c.Position, c.Department, c.Kind, start, c.EndDate, c.Currency, c.MonthlyGross, command.Audit, clock.UtcNow);
        if (contract.IsFailure)
        {
            return contract.Error;
        }

        employees.AddContract(contract.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, contract.Value.Id, "ContractDefined", contract.Value.Position));
        await unitOfWork.Commit(ct);
        return contract.Value.Id;
    }
}
