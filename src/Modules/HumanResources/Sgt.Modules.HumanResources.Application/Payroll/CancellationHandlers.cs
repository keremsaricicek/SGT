using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Payroll;

public sealed record CancellationView(Guid Id, string Kind, Guid ItemId, Guid EmployeeId, string Currency, decimal Remaining, string Status, Guid RequestedBy, Guid? DecidedBy)
{
    public static CancellationView From(PayrollItemCancellation c) =>
        new(c.Id, c.Kind.ToString(), c.ItemId, c.EmployeeId.Value, c.Currency, c.Remaining, c.Status.ToString(), c.RequestAudit.Actor.Value, c.Decision.DecidedBy?.Value);
}

/// <summary>
/// Onaylı avans/kesintinin kalan kısmını bordro dışına alma talebi (dört göz). RequestId talep kimliğidir (idempotency). Kalem onaylı olmalı,
/// açık bir koşuya bağlı olmamalı, kalan tutarı bulunmalı ve başka iptal talebi olmamalıdır.
/// </summary>
public sealed record RequestCancellationCommand(TenantId TenantId, Guid RequestId, PayrollItemKind Kind, Guid ItemId, AuditContext Audit);

public sealed class RequestCancellationHandler(IPayrollCancellationRepository cancellations, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestCancellationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestCancellationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await cancellations.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameAs(command.Kind, command.ItemId) ? existing.Id : HrErrors.DuplicateRequestMismatch;
        }

        if (!Enum.IsDefined(command.Kind))
        {
            return HrErrors.InvalidCancellation;
        }

        var item = await cancellations.FindItem(command.TenantId, command.Kind, command.ItemId, null, ct);
        if (item is null)
        {
            return command.Kind == PayrollItemKind.Advance ? HrErrors.AdvanceNotFound : HrErrors.DeductionNotFound;
        }

        var remaining = CancellationRules.Remaining(command.Kind, item);
        if (!CancellationRules.IsCancellable(item, remaining))
        {
            return HrErrors.ItemNotCancellable;
        }

        var at = clock.UtcNow;
        var opened = PayrollItemCancellation.Open(command.RequestId, command.TenantId, command.Kind, command.ItemId, item.EmployeeId, item.Currency, remaining, command.Audit, at);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        cancellations.Add(opened.Value);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Cancellation", opened.Value.Id, "Requested", $"{command.Kind} {remaining} {item.Currency}"));
        await unitOfWork.Commit(ct);
        return opened.Value.Id;
    }
}

public sealed record DecideCancellationCommand(TenantId TenantId, Guid CancellationId, bool Approve, AuditContext Audit);

/// <summary>
/// İkinci kişi onaylar/reddeder. Onayda kalem durumu yeniden okunur: bu arada bordroya bağlandıysa veya kalan tutar değiştiyse onay reddedilir (bayat talep).
/// Onaylanan iptal PayrollChangedV1 ("Cancelled", kalan tutar = bordro dışı ayrı alacak) ile denetime düşer.
/// </summary>
public sealed class DecideCancellationHandler(IPayrollCancellationRepository cancellations, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideCancellationCommand>
{
    public async Task<Result> Handle(DecideCancellationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var cancellation = await cancellations.Get(command.TenantId, command.CancellationId, ct);
        if (cancellation is null)
        {
            return HrErrors.CancellationNotFound;
        }

        var allowed = cancellation.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve)
        {
            var item = await cancellations.FindItem(command.TenantId, cancellation.Kind, cancellation.ItemId, cancellation.Id, ct);
            if (item is null || !CancellationRules.IsCancellable(item, CancellationRules.Remaining(cancellation.Kind, item)))
            {
                return HrErrors.CancellationStale;
            }

            if (CancellationRules.Remaining(cancellation.Kind, item) != cancellation.Remaining)
            {
                return HrErrors.CancellationStale;
            }
        }

        var at = clock.UtcNow;
        var decided = cancellation.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        cancellations.SaveDecision(cancellation);
        outbox.Add(Pay.Changed(command.TenantId, command.Audit, at, "Cancellation", cancellation.Id, command.Approve ? "Cancelled" : "Rejected", $"{cancellation.Kind} {cancellation.Remaining} {cancellation.Currency}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListCancellationsQuery(TenantId TenantId, DecisionStatus? Status, EmployeeId? EmployeeId, string? Cursor, int Limit);

public sealed class ListCancellationsHandler(IPayrollCancellationRepository cancellations) : IQueryHandler<ListCancellationsQuery, Result<Page<CancellationView>>>
{
    public async Task<Result<Page<CancellationView>>> Handle(ListCancellationsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (at, id, valid) = Cursors.Parse(query.Cursor);
        if (!valid)
        {
            return HrErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await cancellations.List(query.TenantId, new DecisionPageRequest(query.Status, query.EmployeeId, at, id, limit + 1), ct);
        return PageMapping.Map(rows, limit, CancellationView.From, r => (r.RequestedAt, r.Id));
    }
}

internal static class CancellationRules
{
    public static decimal Remaining(PayrollItemKind kind, CancellableItem item) =>
        kind == PayrollItemKind.Advance ? item.Amount - item.Recovered : item.Amount;

    public static bool IsCancellable(CancellableItem item, decimal remaining) =>
        item.Status == DecisionStatus.Approved && !item.InOpenRun && !item.OtherCancellationExists && remaining > 0;
}
