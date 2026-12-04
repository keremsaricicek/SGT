using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Journals;

/// <summary>Elle yevmiye satırı: taraf Debit/Credit, tutar pozitif.</summary>
public sealed record ManualLine(string AccountCode, string Currency, string Side, decimal Amount, string? Memo);

/// <summary>JournalId istemcinin idempotency anahtarıdır.</summary>
public sealed record PostJournalCommand(TenantId TenantId, Guid JournalId, DateOnly EntryDate, string Description, IReadOnlyList<ManualLine> Lines, AuditContext Audit);

public sealed record GetJournalQuery(TenantId TenantId, Guid JournalId);

public sealed record ListJournalsQuery(TenantId TenantId, DateOnly? From, DateOnly? To, string? AccountCode, string? Cursor, int Limit);

public sealed class PostJournalHandler(AccountValidator validator, JournalPoster poster, IAccountingUnitOfWork unitOfWork, IClock clock) : ICommandHandler<PostJournalCommand, Guid>
{
    public async Task<Result<Guid>> Handle(PostJournalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (DeterministicIds.IsReserved(command.JournalId))
        {
            return AccountingErrors.ReservedId;
        }

        var drafts = new List<JournalLineDraft>();
        foreach (var line in command.Lines ?? [])
        {
            var side = line.Side?.Trim();
            if (!string.Equals(side, "Debit", StringComparison.OrdinalIgnoreCase) && !string.Equals(side, "Credit", StringComparison.OrdinalIgnoreCase))
            {
                return AccountingErrors.InvalidSide;
            }

            if (line.Amount <= 0)
            {
                return AccountingErrors.InvalidAmount;
            }

            drafts.Add(new JournalLineDraft(line.AccountCode, line.Currency, string.Equals(side, "Debit", StringComparison.OrdinalIgnoreCase) ? line.Amount : -line.Amount, line.Memo));
        }

        var existing = await poster.Find(command.TenantId, command.JournalId, ct);
        if (existing is not null)
        {
            return existing.Source == JournalSource.Manual && existing.IsSameRequest(command.EntryDate, command.Description, drafts)
                ? existing.Id
                : AccountingErrors.DuplicateRequestMismatch;
        }

        if (drafts.Count >= 2 && await validator.EnsureActive(command.TenantId, drafts.Select(d => d.AccountCode ?? string.Empty), ct) is { } invalid)
        {
            return invalid;
        }

        var posted = await poster.Post(
            new PostingRequest(command.JournalId, command.TenantId, command.EntryDate, command.Description, JournalSource.Manual, null, null, 0, drafts, clock.UtcNow, command.Audit),
            ct);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        await unitOfWork.Commit(ct);
        return posted.Value.Id;
    }
}

public sealed class GetJournalHandler(IJournalRepository journals) : IQueryHandler<GetJournalQuery, JournalView?>
{
    public async Task<JournalView?> Handle(GetJournalQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var journal = await journals.Get(query.TenantId, query.JournalId, ct);
        return journal is null ? null : ToView(journal);
    }

    internal static JournalView ToView(Journal j) => new(
        j.Id, j.Number, j.EntryDate, j.Description, j.Source.ToString(), j.SourceKey, j.ReversesJournalId, j.PostedAt, j.Audit.Actor.Value,
        j.Lines.Select(l => new JournalLineView(l.AccountCode, l.Currency, l.Amount > 0 ? l.Amount : 0, l.Amount < 0 ? -l.Amount : 0, l.RateTry, l.TryAmount, l.Memo)).ToList());
}

public sealed class ListJournalsHandler(IJournalRepository journals) : IQueryHandler<ListJournalsQuery, Result<JournalPage>>
{
    public async Task<Result<JournalPage>> Handle(ListJournalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        long? before = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            if (!long.TryParse(query.Cursor, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n))
            {
                return AccountingErrors.InvalidPage;
            }

            before = n;
        }

        if (query.From > query.To)
        {
            return AccountingErrors.InvalidRange;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await journals.List(query.TenantId, new JournalPageRequest(query.From, query.To, query.AccountCode?.Trim(), before, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new JournalPage(items, rows.Count > limit ? items[^1].Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
    }
}
