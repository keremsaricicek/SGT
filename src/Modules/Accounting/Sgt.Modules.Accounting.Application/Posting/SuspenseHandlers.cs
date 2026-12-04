using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Posting;

/// <summary>
/// Açık askı kayıtlarını sayfa sayfa (en çok 100, eskiden yeniye) yeniden dener. Cursor: önceki yanıtın NextCursor'ı; çözülemeyen kayıtlar sonrakileri bloke etmez.
/// EntryDate: kapalı dönemdeki kayıtlar için açık dönemde bir tarih.
/// </summary>
public sealed record ReprocessSuspenseCommand(TenantId TenantId, DateOnly? EntryDate, AuditContext Audit, string? Cursor = null);

public sealed record ListSuspenseQuery(TenantId TenantId, SuspenseStatus? Status, string? Cursor, int Limit);

public sealed class ReprocessSuspenseHandler(ISuspenseRepository suspense, AutoPoster autoPoster, JournalPoster poster, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ReprocessSuspenseCommand, ReprocessSummary>
{
    public const int BatchSize = 100;

    public async Task<Result<ReprocessSummary>> Handle(ReprocessSuspenseCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var cursor = Cursors.Parse(command.Cursor);
        if (!cursor.Valid)
        {
            return AccountingErrors.InvalidPage;
        }

        var rows = await suspense.List(command.TenantId, new SuspensePageRequest(SuspenseStatus.Open, cursor.At, cursor.Id, BatchSize + 1), ct);
        var items = rows.Take(BatchSize).ToList();
        var next = rows.Count > BatchSize ? Cursors.Encode(items[^1].RecordedAt, items[^1].Id) : null;
        var resolved = 0;
        foreach (var item in items)
        {
            var batch = new PostingBatch(item.TenantId, item.SourceEventId, item.OccurredAt, item.Audit, []);
            var fact = new SourceFact(item.SourceKey, item.Currency, item.Amount, item.Description);
            var attempt = await autoPoster.Prepare(batch, item.Seq, fact, command.EntryDate, ct);
            if (attempt.Journal is not { } journal)
            {
                continue;
            }

            // Önce askı kaydı kapatılır; kapanmazsa yevmiye hiç saklanmaz (commit'e sızmaz).
            var at = clock.UtcNow;
            if (item.Resolve(journal.Id, command.Audit, at).IsFailure)
            {
                continue;
            }

            poster.Store(journal, batch.Audit);
            suspense.SaveResolution(item);
            outbox.Add(Changes.Of(command.TenantId, command.Audit, at, item.Id, "SuspenseResolved", $"{item.SourceKey} yevmiye {journal.Id}"));
            resolved++;
        }

        if (resolved > 0)
        {
            await unitOfWork.Commit(ct);
        }

        return new ReprocessSummary(items.Count, resolved, items.Count - resolved, next);
    }
}

public sealed class ListSuspenseHandler(ISuspenseRepository suspense) : IQueryHandler<ListSuspenseQuery, Result<SuspensePage>>
{
    public async Task<Result<SuspensePage>> Handle(ListSuspenseQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var cursor = Cursors.Parse(query.Cursor);
        if (!cursor.Valid)
        {
            return AccountingErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await suspense.List(query.TenantId, new SuspensePageRequest(query.Status, cursor.At, cursor.Id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var views = items.Select(i => new SuspenseView(
            i.Id, i.SourceEventId, i.Seq, i.SourceKey, i.Currency, i.Amount, i.Description, i.OccurredAt, i.Reason.ToString(), i.Status.ToString(), i.RecordedAt, i.JournalId)).ToList();
        return new SuspensePage(views, rows.Count > limit ? Cursors.Encode(items[^1].RecordedAt, items[^1].Id) : null);
    }
}
