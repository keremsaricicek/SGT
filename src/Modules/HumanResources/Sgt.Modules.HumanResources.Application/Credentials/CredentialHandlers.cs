using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Credentials;

/// <summary>RequestId süreli belge kimliğidir (idempotency). Etikete kişisel veri/belge numarası yazılmaz.</summary>
public sealed record RecordCredentialCommand(
    TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, CredentialKind Kind, string Label, DateOnly? IssuedOn, DateOnly ExpiresOn, AuditContext Audit);

public sealed class RecordCredentialHandler(IEmployeeRepository employees, ICredentialRepository credentials, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordCredentialCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordCredentialCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await credentials.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.EmployeeId == employee.Id && existing.IsSameAs(command.Kind, command.Label, command.IssuedOn, command.ExpiresOn) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var created = Credential.Create(command.RequestId, employee, command.Kind, command.Label, command.IssuedOn, command.ExpiresOn, command.Audit, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        credentials.Add(created.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, created.Value.Id, "CredentialRecorded", command.Kind.ToString()));
        await unitOfWork.Commit(ct);
        return created.Value.Id;
    }
}

public sealed record CredentialView(Guid Id, string Kind, string Label, DateOnly? IssuedOn, DateOnly ExpiresOn);

public sealed record ListCredentialsQuery(TenantId TenantId, EmployeeId EmployeeId);

public sealed class ListCredentialsHandler(IEmployeeRepository employees, ICredentialRepository credentials)
    : IQueryHandler<ListCredentialsQuery, Result<IReadOnlyList<CredentialView>>>
{
    public async Task<Result<IReadOnlyList<CredentialView>>> Handle(ListCredentialsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await employees.Get(query.TenantId, query.EmployeeId, ct) is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var list = await credentials.List(query.TenantId, query.EmployeeId, 200, ct);
        return Result.Success<IReadOnlyList<CredentialView>>(list.Select(c => new CredentialView(c.Id, c.Kind.ToString(), c.Label, c.IssuedOn, c.ExpiresOn)).ToList());
    }
}

/// <summary>Eşikler boşsa 30/7/0 gün. Çalıştırma günü yerel iş gününe göredir; ikinci çalıştırma etkisizdir.</summary>
public sealed record PublishCredentialAlertsCommand(TenantId TenantId, IReadOnlyList<int>? Thresholds, AuditContext Audit);

public sealed record CredentialAlertsPublished(int Published, int AlreadySent);

/// <summary>
/// Süreli belge uyarıları (Spec 037 KK8). (belge, eşik) başına deterministik olay kimliği + uyarı satırı birlikte yazılır;
/// parti başına tek commit (200 belge), tekrar çalıştırma yalnız eksikleri yazar.
/// </summary>
public sealed class PublishCredentialAlertsHandler(ICredentialRepository credentials, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<PublishCredentialAlertsCommand, CredentialAlertsPublished>
{
    private const int BatchSize = 200;

    public async Task<Result<CredentialAlertsPublished>> Handle(PublishCredentialAlertsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var thresholds = CredentialAlertRule.Normalize(command.Thresholds);
        if (thresholds.IsFailure)
        {
            return thresholds.Error;
        }

        var today = clock.LocalToday();
        var limit = today.AddDays(thresholds.Value[^1]);
        int published = 0, skipped = 0;
        Guid? after = null;
        while (true)
        {
            var batch = await credentials.ExpiringCurrent(command.TenantId, limit, after, BatchSize, ct);
            if (batch.Count == 0)
            {
                break;
            }

            after = batch[^1].Credential.Id;
            var sent = await credentials.WarningsSent(command.TenantId, batch.Select(b => b.Credential.Id).ToList(), ct);
            var wrote = false;
            foreach (var (credential, number) in batch)
            {
                var daysLeft = credential.ExpiresOn.DayNumber - today.DayNumber;
                if (CredentialAlertRule.Applicable(daysLeft, thresholds.Value) is not { } threshold)
                {
                    continue;
                }

                if (sent.Contains((credential.Id, threshold)))
                {
                    skipped++;
                    continue;
                }

                var eventId = DeterministicEventId.For(command.TenantId, credential.Id, $"credential-expiry:{threshold}");
                var at = clock.UtcNow;
                credentials.AddWarning(command.TenantId, credential.Id, threshold, eventId, at);
                outbox.Add(new StaffCredentialExpiringV1(
                    eventId, command.Audit.CorrelationId, at, command.TenantId, credential.EmployeeId.Value, number, credential.Id,
                    credential.Kind.ToString(), credential.Label, credential.ExpiresOn, daysLeft, threshold));
                published++;
                wrote = true;
            }

            if (wrote)
            {
                await unitOfWork.Commit(ct);
            }

            if (batch.Count < BatchSize)
            {
                break;
            }
        }

        return new CredentialAlertsPublished(published, skipped);
    }
}
