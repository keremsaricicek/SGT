using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Ports;

public sealed record AccountView(string Code, string Name, string Kind, string? ParentCode, bool IsActive);

public sealed record AccountPage(IReadOnlyList<AccountView> Items, string? NextCursor);

public sealed record JournalLineView(string AccountCode, string Currency, decimal Debit, decimal Credit, decimal RateTry, decimal TryAmount, string? Memo);

public sealed record JournalView(
    Guid Id, long Number, DateOnly EntryDate, string Description, string Source, string? SourceKey, Guid? ReversesJournalId,
    DateTimeOffset PostedAt, Guid PostedBy, IReadOnlyList<JournalLineView> Lines);

public sealed record JournalPage(IReadOnlyList<JournalSummary> Items, string? NextCursor);

public sealed record ReversalView(
    Guid Id, Guid JournalId, DateOnly EntryDate, string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt, Guid? ReversalJournalId);

public sealed record ReversalPage(IReadOnlyList<ReversalView> Items, string? NextCursor);

public sealed record MappingView(string SourceKey, string DebitAccount, string CreditAccount, decimal? TaxRatePercent, string? TaxAccount);

public sealed record MappingProposalView(
    Guid Id, MappingView Mapping, string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record MappingProposalPage(IReadOnlyList<MappingProposalView> Items, string? NextCursor);

public sealed record SuspenseView(
    Guid Id, Guid SourceEventId, int Seq, string SourceKey, string Currency, decimal Amount, string Description, DateTimeOffset OccurredAt,
    string Reason, string Status, DateTimeOffset RecordedAt, Guid? JournalId);

public sealed record SuspensePage(IReadOnlyList<SuspenseView> Items, string? NextCursor);

public sealed record PeriodView(Guid Id, int Year, int Month, DateTimeOffset LockedAt, Guid LockedBy);

public sealed record PeriodPage(IReadOnlyList<PeriodView> Items, string? NextCursor);

/// <summary>NextCursor doluysa daha fazla açık askı kaydı vardır; aynı komut imleçle tekrar çağrılır (çözülemeyen kayıtlar sırayı bloke etmez).</summary>
public sealed record ReprocessSummary(int Attempted, int Resolved, int StillOpen, string? NextCursor = null);

public sealed record ReopeningView(
    Guid Id, int Year, int Month, string Status, DateTimeOffset RequestedAt, Guid RequestedBy, string ReasonCode, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record ReopeningPage(IReadOnlyList<ReopeningView> Items, string? NextCursor);
