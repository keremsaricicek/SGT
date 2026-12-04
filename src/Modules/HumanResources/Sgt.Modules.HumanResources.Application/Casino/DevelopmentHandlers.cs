using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Casino;

public sealed record BackgroundCheckView(Guid Id, Guid? EmployeeId, Guid? CandidateId, string Kind, string Result, DateOnly? ValidUntil, DateTimeOffset RecordedAt, Guid RecordedBy)
{
    public static BackgroundCheckView From(BackgroundCheck c) =>
        new(c.Id, c.EmployeeId?.Value, c.CandidateId, c.Kind.ToString(), c.Result.ToString(), c.ValidUntil, c.RecordedAt, c.Audit.Actor.Value);
}

/// <summary>Personel VEYA aday için (tam biri). RequestId kayıt kimliğidir. Append-only: sonuç değişirse yeni kayıt yazılır, en son kayıt güncel sayılır.</summary>
public sealed record RecordBackgroundCheckCommand(
    TenantId TenantId, Guid RequestId, EmployeeId? EmployeeId, Guid? CandidateId, BackgroundCheckKind Kind, BackgroundCheckResult Result, DateOnly? ValidUntil, AuditContext Audit);

public sealed class RecordBackgroundCheckHandler(
    IEmployeeRepository employees, ICandidateRepository candidates, IBackgroundCheckRepository checks, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordBackgroundCheckCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordBackgroundCheckCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if ((command.EmployeeId is null) == (command.CandidateId is null))
        {
            return HrErrors.InvalidBackgroundCheck;
        }

        var existing = await checks.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(command.EmployeeId, command.CandidateId, command.Kind, command.Result, command.ValidUntil) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var today = clock.LocalToday();
        var at = clock.UtcNow;
        Result<BackgroundCheck> check;
        string label;
        if (command.EmployeeId is { } employeeId)
        {
            var employee = await employees.Get(command.TenantId, employeeId, ct);
            if (employee is null)
            {
                return HrErrors.EmployeeNotFound;
            }

            check = BackgroundCheck.ForEmployee(command.RequestId, employee, command.Kind, command.Result, command.ValidUntil, today, command.Audit, at);
            label = employee.Number.Value;
        }
        else
        {
            var candidate = await candidates.Get(command.TenantId, command.CandidateId!.Value, ct);
            if (candidate is null)
            {
                return HrErrors.CandidateNotFound;
            }

            check = BackgroundCheck.ForCandidate(command.RequestId, candidate, command.Kind, command.Result, command.ValidUntil, today, command.Audit, at);
            label = "ADAY";
        }

        if (check.IsFailure)
        {
            return check.Error;
        }

        checks.Add(check.Value);
        outbox.Add(StaffAudit.For(command.TenantId, command.Audit, at, check.Value.Id, label, "BackgroundCheckRecorded", $"{command.Kind} {command.Result}"));
        await unitOfWork.Commit(ct);
        return check.Value.Id;
    }

}

public sealed record ListBackgroundChecksQuery(TenantId TenantId, EmployeeId? EmployeeId, Guid? CandidateId, string? Cursor, int Limit);

public sealed class ListBackgroundChecksHandler(IBackgroundCheckRepository checks) : IQueryHandler<ListBackgroundChecksQuery, Result<Page<BackgroundCheckView>>>
{
    public async Task<Result<Page<BackgroundCheckView>>> Handle(ListBackgroundChecksQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await checks.List(query.TenantId, new RecordPageRequest(query.EmployeeId, query.CandidateId, null, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, BackgroundCheckView.From, r => (r.RecordedAt, r.Id));
    }
}

public sealed record PerformanceView(Guid Id, Guid EmployeeId, DateOnly PeriodStart, DateOnly PeriodEnd, int Score, string Comment, DateTimeOffset RecordedAt, Guid RecordedBy)
{
    public static PerformanceView From(PerformanceReview r) => new(r.Id, r.EmployeeId.Value, r.PeriodStart, r.PeriodEnd, r.Score, r.Comment, r.RecordedAt, r.Audit.Actor.Value);
}

/// <summary>RequestId kayıt kimliğidir. Yorum kısa tutulur; kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RecordPerformanceCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, DateOnly PeriodStart, DateOnly PeriodEnd, int Score, string? Comment, AuditContext Audit);

public sealed class RecordPerformanceHandler(IEmployeeRepository employees, IPerformanceRepository reviews, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordPerformanceCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordPerformanceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await reviews.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.PeriodStart, command.PeriodEnd, command.Score, command.Comment) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var review = PerformanceReview.Record(command.RequestId, employee, command.PeriodStart, command.PeriodEnd, command.Score, command.Comment, clock.LocalToday(), command.Audit, at);
        if (review.IsFailure)
        {
            return review.Error;
        }

        reviews.Add(review.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, at, review.Value.Id, "PerformanceRecorded", $"puan {command.Score}"));
        await unitOfWork.Commit(ct);
        return review.Value.Id;
    }
}

public sealed record ListPerformanceQuery(TenantId TenantId, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListPerformanceHandler(IPerformanceRepository reviews) : IQueryHandler<ListPerformanceQuery, Result<Page<PerformanceView>>>
{
    public async Task<Result<Page<PerformanceView>>> Handle(ListPerformanceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await reviews.List(query.TenantId, new RecordPageRequest(query.EmployeeId, null, null, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, PerformanceView.From, r => (r.RecordedAt, r.Id));
    }
}

public sealed record DisciplineView(Guid Id, Guid EmployeeId, string Kind, DateOnly Date, string Description, DateTimeOffset RecordedAt, Guid RecordedBy)
{
    public static DisciplineView From(DisciplineRecord r) => new(r.Id, r.EmployeeId.Value, r.Kind.ToString(), r.Date, r.Description, r.RecordedAt, r.Audit.Actor.Value);
}

/// <summary>RequestId kayıt kimliğidir. Açıklama kısa tutulur; kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RecordDisciplineCommand(TenantId TenantId, Guid RequestId, EmployeeId EmployeeId, DisciplineKind Kind, DateOnly Date, string? Description, AuditContext Audit);

public sealed class RecordDisciplineHandler(IEmployeeRepository employees, IDisciplineRepository records, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordDisciplineCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordDisciplineCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var existing = await records.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(employee.Id, command.Kind, command.Date, command.Description) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var record = DisciplineRecord.Record(command.RequestId, employee, command.Kind, command.Date, command.Description, clock.LocalToday(), command.Audit, at);
        if (record.IsFailure)
        {
            return record.Error;
        }

        records.Add(record.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, at, record.Value.Id, "DisciplineRecorded", command.Kind.ToString()));
        await unitOfWork.Commit(ct);
        return record.Value.Id;
    }
}

public sealed record ListDisciplineQuery(TenantId TenantId, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListDisciplineHandler(IDisciplineRepository records) : IQueryHandler<ListDisciplineQuery, Result<Page<DisciplineView>>>
{
    public async Task<Result<Page<DisciplineView>>> Handle(ListDisciplineQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await records.List(query.TenantId, new RecordPageRequest(query.EmployeeId, null, null, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, DisciplineView.From, r => (r.RecordedAt, r.Id));
    }
}
