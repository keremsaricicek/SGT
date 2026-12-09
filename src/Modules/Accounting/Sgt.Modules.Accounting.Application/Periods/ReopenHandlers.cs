using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Periods;

/// <summary>RequestId idempotency anahtarıdır. Gerekçe kodu (Audit.Reason) zorunludur; talep eden onaylayamaz.</summary>
public sealed record RequestPeriodReopeningCommand(TenantId TenantId, Guid RequestId, int Year, int Month, AuditContext Audit);

public sealed record DecidePeriodReopeningCommand(TenantId TenantId, Guid RequestId, bool Approve, AuditContext Audit);

public sealed record ListReopeningsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed class RequestPeriodReopeningHandler(IPeriodRepository periods, IPeriodReopeningRepository reopenings, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestPeriodReopeningCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestPeriodReopeningCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await reopenings.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.Year, command.Month) ? existing.Id : AccountingErrors.DuplicateRequestMismatch;
        }

        var at = clock.UtcNow;
        var request = PeriodReopening.Request(command.RequestId, command.TenantId, command.Year, command.Month, command.Audit, at);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (!await periods.IsClosed(command.TenantId, new DateOnly(command.Year, command.Month, 1), ct))
        {
            return AccountingErrors.PeriodNotClosed;
        }

        if (await reopenings.HasPending(command.TenantId, command.Year, command.Month, ct))
        {
            return AccountingErrors.PendingReopeningExists;
        }

        reopenings.Add(request.Value);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, request.Value.Id, "PeriodReopenRequested", $"{command.Year}-{command.Month:00}"));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

/// <summary>Onayda dönemin hâlâ etkin kapalı olduğu yeniden okunur; onay dönemi açar, kilit kaydı silinmez.</summary>
public sealed class DecidePeriodReopeningHandler(IPeriodRepository periods, IPeriodReopeningRepository reopenings, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecidePeriodReopeningCommand>
{
    public async Task<Result> Handle(DecidePeriodReopeningCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await reopenings.Get(command.TenantId, command.RequestId, ct);
        if (request is null)
        {
            return AccountingErrors.ReopeningNotFound;
        }

        var allowed = request.Decision.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve && !await periods.IsClosed(command.TenantId, new DateOnly(request.Year, request.Month, 1), ct))
        {
            return AccountingErrors.PeriodNotClosed;
        }

        var at = clock.UtcNow;
        var decided = request.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        reopenings.SaveDecision(request);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, request.Id, command.Approve ? "PeriodReopened" : "PeriodReopenRejected", $"{request.Year}-{request.Month:00}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class ListReopeningsHandler(IPeriodReopeningRepository reopenings) : IQueryHandler<ListReopeningsQuery, Result<ReopeningPage>>
{
    public async Task<Result<ReopeningPage>> Handle(ListReopeningsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var cursor = Cursors.Parse(query.Cursor);
        if (!cursor.Valid)
        {
            return AccountingErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await reopenings.List(query.TenantId, new ReopeningPageRequest(query.Status, cursor.At, cursor.Id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var views = items.Select(r => new ReopeningView(
            r.Id, r.Year, r.Month, r.Decision.Status.ToString(), r.RequestedAt, r.RequestAudit.Actor.Value, r.RequestAudit.Reason.Value, r.Decision.DecidedBy?.Value, r.Decision.DecidedAt)).ToList();
        return new ReopeningPage(views, rows.Count > limit ? Cursors.Encode(items[^1].RequestedAt, items[^1].Id) : null);
    }
}
