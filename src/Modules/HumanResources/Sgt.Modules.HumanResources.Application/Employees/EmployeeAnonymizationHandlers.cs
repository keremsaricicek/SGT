using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Employees;

/// <summary>RequestId istemci idempotency anahtarıdır (Spec 054 KK2).</summary>
public sealed record RequestEmployeeAnonymizationCommand(TenantId TenantId, EmployeeId EmployeeId, Guid RequestId, AuditContext Audit);

public sealed record DecideEmployeeAnonymizationCommand(TenantId TenantId, EmployeeId EmployeeId, Guid RequestId, bool Approve, AuditContext Audit);

public sealed record EmployeeAnonymizationView(Guid Id, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record ListEmployeeAnonymizationsQuery(TenantId TenantId, EmployeeId EmployeeId);

internal static class AnonymizationRules
{
    /// <summary>Saklama süresi yapılandırılmamışsa anonimleştirme yapılmaz; süre dolmamışsa reddedilir.</summary>
    public static Result Check(Employee employee, HrRetentionOptions options, DateOnly today)
    {
        if (employee.IsAnonymized)
        {
            return HrErrors.AlreadyAnonymized;
        }

        if (options.AnonymizationRetentionYears is not { } years)
        {
            return HrErrors.RetentionNotConfigured;
        }

        if (employee.IsActive || employee.RetentionStart is not { } terminated)
        {
            return HrErrors.AnonymizationNotAllowed;
        }

        return terminated.AddYears(years) > today ? HrErrors.RetentionNotElapsed : Result.Success();
    }
}

public sealed class RequestEmployeeAnonymizationHandler(
    IEmployeeRepository employees, IEmployeeAnonymizationRepository requests, HrRetentionOptions options, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestEmployeeAnonymizationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestEmployeeAnonymizationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await requests.Get(command.TenantId, command.RequestId, ct) is { } existing)
        {
            return existing.EmployeeId == command.EmployeeId ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var allowed = AnonymizationRules.Check(employee, options, clock.LocalToday());
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        if (await requests.HasPending(command.TenantId, command.EmployeeId, ct))
        {
            return HrErrors.AnonymizationExists;
        }

        var request = EmployeeAnonymization.Open(command.RequestId, command.TenantId, command.EmployeeId, command.Audit, clock.UtcNow);
        requests.Add(request);
        await unitOfWork.Commit(ct);
        return request.Id;
    }
}

/// <summary>İkinci kişi karar verir; onayda süre/durum yeniden denetlenir ve personel kaydı tek işlemde anonimleşir. Bordro, sözleşme ve izin kayıtları silinmez.</summary>
public sealed class DecideEmployeeAnonymizationHandler(
    IEmployeeRepository employees, IEmployeeAnonymizationRepository requests, HrRetentionOptions options, IEmployeeDataEraser eraser, IEmployeeDocumentStore documents,
    IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideEmployeeAnonymizationCommand>
{
    public async Task<Result> Handle(DecideEmployeeAnonymizationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await requests.Get(command.TenantId, command.RequestId, ct);
        if (request is null || request.EmployeeId != command.EmployeeId)
        {
            return HrErrors.AnonymizationNotFound;
        }

        var allowed = request.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var at = clock.UtcNow;
        IReadOnlyList<string> files = [];
        if (command.Approve)
        {
            var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
            if (employee is null)
            {
                return HrErrors.EmployeeNotFound;
            }

            var checkedRule = AnonymizationRules.Check(employee, options, clock.LocalToday());
            if (checkedRule.IsFailure)
            {
                return checkedRule;
            }

            var done = employee.Anonymize(options.AnonymizationRetentionYears!.Value, clock.LocalToday(), at);
            if (done.IsFailure)
            {
                return done;
            }

            employees.Save(employee);
            files = await eraser.Schedule(command.TenantId, command.EmployeeId, ct);
            outbox.Add(Staff.Changed(employee, command.Audit, at, employee.Id.Value, "EmployeeAnonymized", "ANON"));
        }

        var decided = request.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        requests.SaveDecision(request);
        await unitOfWork.Commit(ct);

        // Belge dosyaları veritabanı işlemi başarıyla bittikten sonra diskten silinir (şifreli içerik; metaveri zaten maskelendi).
        foreach (var key in files)
        {
            await documents.Delete(key, ct);
        }

        return Result.Success();
    }
}

public sealed class ListEmployeeAnonymizationsHandler(IEmployeeAnonymizationRepository requests) : IQueryHandler<ListEmployeeAnonymizationsQuery, IReadOnlyList<EmployeeAnonymizationView>>
{
    public async Task<IReadOnlyList<EmployeeAnonymizationView>> Handle(ListEmployeeAnonymizationsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await requests.ListForEmployee(query.TenantId, query.EmployeeId, ct))
            .Select(r => new EmployeeAnonymizationView(r.Id, r.Status.ToString(), r.RequestAudit.Actor.Value, r.Decision.DecidedBy?.Value)).ToList();
    }
}
