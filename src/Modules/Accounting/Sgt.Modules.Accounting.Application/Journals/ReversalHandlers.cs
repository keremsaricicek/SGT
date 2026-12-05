using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Journals;

/// <summary>RequestId istemcinin idempotency anahtarıdır. EntryDate: ters kaydın tarihi (açık dönemde olmalı).</summary>
public sealed record RequestReversalCommand(TenantId TenantId, Guid RequestId, Guid JournalId, DateOnly EntryDate, AuditContext Audit);

public sealed record DecideReversalCommand(TenantId TenantId, Guid RequestId, bool Approve, AuditContext Audit);

public sealed record ListReversalsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed class RequestReversalHandler(JournalPoster poster, IReversalRepository reversals, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestReversalCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestReversalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await reversals.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.JournalId, command.EntryDate) ? existing.Id : AccountingErrors.DuplicateRequestMismatch;
        }

        var journal = await poster.Find(command.TenantId, command.JournalId, ct);
        if (journal is null)
        {
            return AccountingErrors.JournalNotFound;
        }

        if (journal.Source == JournalSource.Reversal)
        {
            return AccountingErrors.CannotReverseReversal;
        }

        if (await reversals.HasActiveFor(command.TenantId, journal.Id, ct))
        {
            return AccountingErrors.AlreadyReversed;
        }

        if (await poster.IsClosed(command.TenantId, command.EntryDate, ct))
        {
            return AccountingErrors.PeriodClosed;
        }

        var at = clock.UtcNow;
        var request = ReversalRequest.Open(command.RequestId, command.TenantId, journal.Id, command.EntryDate, command.Audit, at);
        reversals.Add(request);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, request.Id, "ReversalRequested", $"Yevmiye {journal.Number}"));
        await unitOfWork.Commit(ct);
        return request.Id;
    }
}

/// <summary>
/// İkinci kişi onaylar/reddeder; öneren karar veremez. Onayda orijinal, dönem kilidi ve tekillik yeniden doğrulanır, ters kayıt yazılır.
/// </summary>
public sealed class DecideReversalHandler(IReversalRepository reversals, JournalPoster poster, DeterministicIds ids, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideReversalCommand>
{
    public async Task<Result> Handle(DecideReversalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await reversals.Get(command.TenantId, command.RequestId, ct);
        if (request is null)
        {
            return AccountingErrors.ReversalNotFound;
        }

        var allowed = request.Decision.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var at = clock.UtcNow;
        if (command.Approve)
        {
            var original = await poster.Find(command.TenantId, request.JournalId, ct);
            if (original is null)
            {
                return AccountingErrors.JournalNotFound;
            }

            // Ters kayıt kimliği istemci kimliğinden anahtarlı HMAC ile türer ve ayrılmış sürümdedir: elle kayıtla önceden alınamaz.
            var reversalId = ids.For(command.TenantId, request.Id, 0, "reversal");
            if (await poster.Find(command.TenantId, reversalId, ct) is { } taken && (taken.Source != JournalSource.Reversal || taken.ReversesJournalId != original.Id))
            {
                return AccountingErrors.IdConflict;
            }

            var reversal = Journal.ReverseOf(original, reversalId, request.EntryDate, command.Audit, at);
            if (reversal.IsFailure)
            {
                return reversal.Error;
            }

            var stored = await poster.Record(reversal.Value, ct);
            if (stored.IsFailure)
            {
                return stored;
            }

            request.LinkReversal(reversal.Value.Id);
        }

        var decided = request.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        reversals.SaveDecision(request);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, request.Id, command.Approve ? "ReversalApproved" : "ReversalRejected", $"Yevmiye {request.JournalId}"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class ListReversalsHandler(IReversalRepository reversals) : IQueryHandler<ListReversalsQuery, Result<ReversalPage>>
{
    public async Task<Result<ReversalPage>> Handle(ListReversalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var cursor = Cursors.Parse(query.Cursor);
        if (!cursor.Valid)
        {
            return AccountingErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await reversals.List(query.TenantId, new ReversalPageRequest(query.Status, cursor.At, cursor.Id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var views = items.Select(r => new ReversalView(
            r.Id, r.JournalId, r.EntryDate, r.Decision.Status.ToString(), r.RequestedAt, r.RequestAudit.Actor.Value, r.Decision.DecidedBy?.Value, r.Decision.DecidedAt, r.ReversalJournalId)).ToList();
        return new ReversalPage(views, rows.Count > limit ? Cursors.Encode(items[^1].RequestedAt, items[^1].Id) : null);
    }
}
