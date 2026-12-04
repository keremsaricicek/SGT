using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Casino;

public sealed record StageChangeView(int Seq, string? From, string To, DateTimeOffset At, Guid By);

public sealed record CandidateView(
    Guid Id, string FirstName, string LastName, string? Contact, string Position, string Stage, Guid? HiredEmployeeId, DateTimeOffset CreatedAt, IReadOnlyList<StageChangeView> History)
{
    public static CandidateView From(Candidate c, IReadOnlyList<CandidateStageChange> history) =>
        new(c.Id, c.FirstName, c.LastName, c.Contact, c.Position, c.Stage.ToString(), c.HiredEmployeeId, c.CreatedAt,
            history.Select(h => new StageChangeView(h.Seq, h.From?.ToString(), h.To.ToString(), h.At, h.Audit.Actor.Value)).ToList());
}

public sealed record CandidateListItem(Guid Id, string FirstName, string LastName, string Position, string Stage);

/// <summary>RequestId aday kimliğidir (idempotency). İletişim kişisel veridir (şifreli saklanır).</summary>
public sealed record AddCandidateCommand(TenantId TenantId, Guid RequestId, string FirstName, string LastName, string? Contact, string Position, AuditContext Audit);

public sealed class AddCandidateHandler(ICandidateRepository candidates, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<AddCandidateCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddCandidateCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var at = clock.UtcNow;
        var candidate = Candidate.Create(command.RequestId, command.TenantId, command.FirstName, command.LastName, command.Contact, command.Position, command.Audit, at);
        if (candidate.IsFailure)
        {
            return candidate.Error;
        }

        var existing = await candidates.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameApplication(command.FirstName, command.LastName, command.Contact, command.Position) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        candidates.Add(candidate.Value);
        outbox.Add(StaffAudit.For(command.TenantId, command.Audit, at, candidate.Value.Id, "ADAY", "CandidateAdded", command.Position));
        await unitOfWork.Commit(ct);
        return candidate.Value.Id;
    }
}

public sealed record MoveCandidateCommand(TenantId TenantId, Guid CandidateId, CandidateStage Stage, AuditContext Audit);

public sealed class MoveCandidateHandler(ICandidateRepository candidates, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<MoveCandidateCommand>
{
    public async Task<Result> Handle(MoveCandidateCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var candidate = await candidates.Get(command.TenantId, command.CandidateId, ct);
        if (candidate is null)
        {
            return HrErrors.CandidateNotFound;
        }

        var change = candidate.MoveTo(command.Stage, command.Audit, clock.UtcNow);
        if (change.IsFailure)
        {
            return change.Error;
        }

        candidates.SaveStageChange(candidate, change.Value);
        outbox.Add(StaffAudit.For(command.TenantId, command.Audit, clock.UtcNow, candidate.Id, "ADAY", "CandidateStageChanged", $"{change.Value.From} -> {change.Value.To}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>RequestId yeni personelin kimliğidir (idempotency). Teklif aşamasındaki aday, kara liste kontrolüyle ve aynı işlemde personele dönüşür.</summary>
public sealed record HireCandidateCommand(TenantId TenantId, Guid RequestId, Guid CandidateId, EmployeeDetails Details, DateOnly HireDate, ContractData Contract, AuditContext Audit);

public sealed class HireCandidateHandler(ICandidateRepository candidates, IEmployeeRepository employees, EmployeeOnboarding onboarding, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<HireCandidateCommand, EmployeeHired>
{
    public async Task<Result<EmployeeHired>> Handle(HireCandidateCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var candidate = await candidates.Get(command.TenantId, command.CandidateId, ct);
        if (candidate is null)
        {
            return HrErrors.CandidateNotFound;
        }

        if (candidate.Stage == CandidateStage.Hired)
        {
            var hired = candidate.HiredEmployeeId is { } id && id == command.RequestId ? await employees.Get(command.TenantId, new EmployeeId(id), ct) : null;
            return hired is null ? HrErrors.CandidateNotInOffer : new EmployeeHired(hired.Id.Value, hired.Number.Value);
        }

        var normalized = command.Details.Normalize(clock.LocalToday());
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        var at = clock.UtcNow;
        var change = candidate.Hire(command.RequestId, command.Audit, at);
        if (change.IsFailure)
        {
            return change.Error;
        }

        var added = await onboarding.Add(command.TenantId, command.RequestId, normalized.Value, command.HireDate, command.Contract, command.Audit, ct);
        if (added.IsFailure)
        {
            return added.Error;
        }

        candidates.SaveStageChange(candidate, change.Value);
        outbox.Add(StaffAudit.For(command.TenantId, command.Audit, at, candidate.Id, "ADAY", "CandidateStageChanged", "Offer -> Hired"));
        await unitOfWork.Commit(ct);
        return added.Value;
    }
}

public sealed record GetCandidateQuery(TenantId TenantId, Guid CandidateId);

public sealed class GetCandidateHandler(ICandidateRepository candidates) : IQueryHandler<GetCandidateQuery, CandidateView?>
{
    public async Task<CandidateView?> Handle(GetCandidateQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var candidate = await candidates.Get(query.TenantId, query.CandidateId, ct);
        return candidate is null ? null : CandidateView.From(candidate, await candidates.History(query.TenantId, candidate.Id, 100, ct));
    }
}

public sealed record ListCandidatesQuery(TenantId TenantId, CandidateStage? Stage, string? Cursor, int Limit);

public sealed class ListCandidatesHandler(ICandidateRepository candidates) : IQueryHandler<ListCandidatesQuery, Result<Page<CandidateListItem>>>
{
    public async Task<Result<Page<CandidateListItem>>> Handle(ListCandidatesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await candidates.List(query.TenantId, new RecordPageRequest(null, null, null, query.Stage, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, c => new CandidateListItem(c.Id, c.FirstName, c.LastName, c.Position, c.Stage.ToString()), c => (c.CreatedAt, c.Id));
    }
}
