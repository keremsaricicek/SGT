using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Payroll;

public sealed record TroncParticipant(EmployeeId EmployeeId, decimal Weight);

public sealed record TroncShareView(Guid EmployeeId, decimal Weight, decimal Amount);

public sealed record TroncView(Guid Id, DateOnly BusinessDate, string Currency, decimal Total, string Status, Guid RequestedBy, Guid? DecidedBy, IReadOnlyList<TroncShareView> Shares)
{
    public static TroncView From(TroncPool p) =>
        new(p.Id, p.BusinessDate, p.Currency, p.Total, p.Status.ToString(), p.RequestAudit.Actor.Value, p.Decision.DecidedBy?.Value,
            p.Shares.Select(s => new TroncShareView(s.EmployeeId.Value, s.Weight, s.Amount)).ToList());
}

/// <summary>RequestId havuz kimliğidir (idempotency). Paylar en büyük kalan yöntemiyle kuruşa dağıtılıp saklanır; katılımcılar aktif personel olmalıdır.</summary>
public sealed record CreateTroncCommand(TenantId TenantId, Guid RequestId, DateOnly BusinessDate, string Currency, decimal Total, IReadOnlyList<TroncParticipant> Participants, AuditContext Audit);

public sealed class CreateTroncHandler(IEmployeeRepository employees, ITroncRepository pools, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CreateTroncCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTroncCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var participants = (command.Participants ?? []).Select(p => (p.EmployeeId, p.Weight)).ToList();
        var at = clock.UtcNow;
        var pool = TroncPool.Open(command.RequestId, command.TenantId, command.BusinessDate, command.Currency, command.Total, participants, clock.LocalToday(), command.Audit, at);
        if (pool.IsFailure)
        {
            return pool.Error;
        }

        var existing = await pools.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(command.BusinessDate, command.Currency, command.Total, participants) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        var active = await employees.ActiveNumbers(command.TenantId, participants.Select(p => p.EmployeeId).ToList(), ct);
        if (participants.Any(p => !active.ContainsKey(p.EmployeeId)))
        {
            return HrErrors.TroncParticipantInactive;
        }

        pools.Add(pool.Value);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Tronc", pool.Value.Id, "Requested", $"{pool.Value.Total} {pool.Value.Currency}"));
        await unitOfWork.Commit(ct);
        return pool.Value.Id;
    }
}

public sealed record DecideTroncCommand(TenantId TenantId, Guid PoolId, bool Approve, AuditContext Audit);

public sealed class DecideTroncHandler(IEmployeeRepository employees, ITroncRepository pools, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecideTroncCommand>
{
    public async Task<Result> Handle(DecideTroncCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var pool = await pools.Get(command.TenantId, command.PoolId, ct);
        if (pool is null)
        {
            return HrErrors.TroncNotFound;
        }

        var allowed = pool.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve)
        {
            var active = await employees.ActiveNumbers(command.TenantId, pool.Shares.Select(s => s.EmployeeId).ToList(), ct);
            if (pool.Shares.Any(s => !active.ContainsKey(s.EmployeeId)))
            {
                return HrErrors.TroncParticipantInactive;
            }
        }

        var at = clock.UtcNow;
        var decided = pool.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        pools.SaveDecision(pool);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Tronc", pool.Id, Pay.Verb(command.Approve)));
        if (command.Approve)
        {
            outbox.Add(new TroncDistributedV1(
                DeterministicEventId.For(command.TenantId, pool.Id, "TroncDistributed"), command.Audit.CorrelationId, at, command.TenantId, command.Audit, pool.Id, pool.BusinessDate, pool.Currency, pool.Total, pool.Shares.Count));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetTroncQuery(TenantId TenantId, Guid PoolId);

public sealed class GetTroncHandler(ITroncRepository pools) : IQueryHandler<GetTroncQuery, TroncView?>
{
    public async Task<TroncView?> Handle(GetTroncQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pool = await pools.Get(query.TenantId, query.PoolId, ct);
        return pool is null ? null : TroncView.From(pool);
    }
}

public sealed record ListTroncQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed class ListTroncHandler(ITroncRepository pools) : IQueryHandler<ListTroncQuery, Result<Page<TroncView>>>
{
    public async Task<Result<Page<TroncView>>> Handle(ListTroncQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await pools.List(query.TenantId, new DecisionPageRequest(query.Status, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, TroncView.From, r => (r.RequestedAt, r.Id));
    }
}
