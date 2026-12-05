using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Payroll;

public sealed record RatesData(
    decimal OvertimeMultiplier, decimal IncomeTaxPercent, decimal EmployeeSocialPercent, decimal EmployerSocialPercent, decimal MonthlyHoursDivisor, bool TroncTaxable, decimal MaxAdvancePercent);

public sealed record RatesView(
    Guid Id, RatesData Rates, string Status, Guid RequestedBy, DateTimeOffset RequestedAt, Guid? DecidedBy)
{
    public static RatesView From(PayrollRates r) =>
        new(r.Id, new RatesData(r.OvertimeMultiplier, r.IncomeTaxPercent, r.EmployeeSocialPercent, r.EmployerSocialPercent, r.MonthlyHoursDivisor, r.TroncTaxable, r.MaxAdvancePercent),
            r.Status.ToString(), r.RequestAudit.Actor.Value, r.RequestedAt, r.Decision.DecidedBy?.Value);
}

/// <summary>RequestId öneri kimliğidir (idempotency). Vergi/SGK oranları sahibin kararına kadar kodda sabit değildir; burada önerilir, dört gözle onaylanır.</summary>
public sealed record ProposePayrollRatesCommand(TenantId TenantId, Guid RequestId, RatesData Rates, AuditContext Audit);

public sealed class ProposePayrollRatesHandler(IPayrollRatesRepository rates, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposePayrollRatesCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposePayrollRatesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var d = command.Rates;
        var at = clock.UtcNow;
        var proposal = PayrollRates.Propose(
            command.RequestId, command.TenantId, d.OvertimeMultiplier, d.IncomeTaxPercent, d.EmployeeSocialPercent, d.EmployerSocialPercent, d.MonthlyHoursDivisor, d.TroncTaxable,
            d.MaxAdvancePercent, command.Audit, at);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        var existing = await rates.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(proposal.Value) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        if (await rates.HasPending(command.TenantId, ct))
        {
            return HrErrors.PendingRatesExist;
        }

        rates.Add(proposal.Value);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Rates", proposal.Value.Id, "Requested"));
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }
}

public sealed record DecidePayrollRatesCommand(TenantId TenantId, Guid RatesId, bool Approve, AuditContext Audit);

public sealed class DecidePayrollRatesHandler(IPayrollRatesRepository rates, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecidePayrollRatesCommand>
{
    public async Task<Result> Handle(DecidePayrollRatesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await rates.Get(command.TenantId, command.RatesId, ct);
        if (proposal is null)
        {
            return HrErrors.RatesNotFound;
        }

        var at = clock.UtcNow;
        var decided = proposal.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        rates.SaveDecision(proposal);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Rates", proposal.Id, Pay.Verb(command.Approve)));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetActiveRatesQuery(TenantId TenantId);

public sealed class GetActiveRatesHandler(IPayrollRatesRepository rates) : IQueryHandler<GetActiveRatesQuery, RatesView?>
{
    public async Task<RatesView?> Handle(GetActiveRatesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var active = await rates.Active(query.TenantId, ct);
        return active is null ? null : RatesView.From(active);
    }
}

public sealed record ListPayrollRatesQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed class ListPayrollRatesHandler(IPayrollRatesRepository rates) : IQueryHandler<ListPayrollRatesQuery, Result<Page<RatesView>>>
{
    public async Task<Result<Page<RatesView>>> Handle(ListPayrollRatesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await rates.List(query.TenantId, new DecisionPageRequest(query.Status, null, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, RatesView.From, r => (r.RequestedAt, r.Id));
    }
}
