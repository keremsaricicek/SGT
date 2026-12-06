using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Infrastructure.Persistence;

/// <summary>Bir istek boyunca saklanacak yeni yevmiyeler ve okunan karar satırları (aynı unit of work içinde yazılır).</summary>
/// <summary>Bakiye özeti üretilecek kapanış (Generation: 0 ilk kilit, ≥1 yeniden kapatma).</summary>
internal sealed record ClosedMonth(TenantId TenantId, int Year, int Month, int Generation);

internal sealed class TrackedAccounting
{
    public List<Journal> NewJournals { get; } = [];

    public Dictionary<Guid, ReversalRow> Reversals { get; } = [];

    public Dictionary<Guid, MappingProposalRow> Proposals { get; } = [];

    public Dictionary<Guid, PeriodReopeningRow> Reopenings { get; } = [];

    public Dictionary<Guid, SuspenseRow> Suspense { get; } = [];

    public Dictionary<string, AccountRow> Accounts { get; } = [];

    /// <summary>Bu işlemde kapatılan dönemler: kilitle aynı işlemde bakiye özeti üretilir.</summary>
    public List<ClosedMonth> ClosedPeriods { get; } = [];
}

internal static class AuditMapping
{
    public static AuditContext ToAudit(AuditedRow r) => new(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId);

    public static void Copy(AuditContext audit, AuditedRow row)
    {
        row.ActorId = audit.Actor.Value;
        row.Terminal = audit.Terminal;
        row.ReasonCode = audit.Reason.Value;
        row.CorrelationId = audit.CorrelationId;
    }

    public static AuditContext? Decision(DecisionRow r) =>
        r.DecidedBy is { } by && r.DecisionTerminal is not null && r.DecisionReasonCode is not null && r.DecisionCorrelationId is { } c
            ? new AuditContext(new UserId(by), r.DecisionTerminal, ReasonCode.Of(r.DecisionReasonCode), c)
            : null;

    public static FourEyesDecision FourEyes(DecisionRow r) =>
        FourEyesDecision.Restore(new UserId(r.ActorId), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } by ? new UserId(by) : null, r.DecidedAt);

    public static void CopyDecision(FourEyesDecision decision, AuditContext? audit, DecisionRow row)
    {
        row.Status = decision.Status.ToString();
        row.DecidedBy = decision.DecidedBy?.Value;
        row.DecidedAt = decision.DecidedAt;
        row.DecisionTerminal = audit?.Terminal;
        row.DecisionReasonCode = audit?.Reason.Value;
        row.DecisionCorrelationId = audit?.CorrelationId;
    }
}

internal sealed class AccountRepository(AccountingDbContext db, TrackedAccounting tracked) : IAccountRepository
{
    public async Task<Account?> Get(TenantId tenantId, string code, CancellationToken ct)
    {
        var row = await db.Accounts.SingleOrDefaultAsync(a => a.TenantId == tenantId.Value && a.Code == code, ct);
        if (row is null)
        {
            return null;
        }

        tracked.Accounts[row.Code] = row;
        return ToDomain(row);
    }

    public void Add(Account account)
    {
        var row = new AccountRow { TenantId = account.TenantId.Value, Code = account.Code, Name = account.Name, Kind = account.Kind.ToString(), IsActive = account.IsActive, CreatedAt = account.CreatedAt };
        AuditMapping.Copy(account.Audit, row);
        db.Accounts.Add(row);
    }

    public void SaveDeactivation(Account account) => tracked.Accounts[account.Code].IsActive = account.IsActive;

    public async Task<IReadOnlyList<Account>> List(TenantId tenantId, AccountPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value);
        if (page.ActiveOnly)
        {
            query = query.Where(a => a.IsActive);
        }

        if (page.AfterCode is { } after)
        {
            // Ordinal sıralama için collation bağımsız karşılaştırma: kod rakam ve noktadan oluşur.
            query = query.Where(a => EF.Functions.Collate(a.Code, "C").CompareTo(after) > 0);
        }

        var rows = await query.OrderBy(a => EF.Functions.Collate(a.Code, "C")).Take(page.Take).ToListAsync(ct);
        return rows.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlySet<string>> ExistingCodes(TenantId tenantId, IReadOnlyCollection<string> codes, CancellationToken ct) =>
        (await db.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value && codes.Contains(a.Code)).Select(a => a.Code).ToListAsync(ct)).ToHashSet();

    public async Task<IReadOnlySet<string>> ActiveCodes(TenantId tenantId, IReadOnlyCollection<string> codes, CancellationToken ct) =>
        (await db.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value && a.IsActive && codes.Contains(a.Code)).Select(a => a.Code).ToListAsync(ct)).ToHashSet();

    private static Account ToDomain(AccountRow r) =>
        Account.Restore(new TenantId(r.TenantId), r.Code, r.Name, Enum.Parse<AccountKind>(r.Kind), r.IsActive, AuditMapping.ToAudit(r), r.CreatedAt);
}

internal sealed class JournalRepository(AccountingDbContext db, TrackedAccounting tracked) : IJournalRepository
{
    public async Task<Journal?> Get(TenantId tenantId, Guid journalId, CancellationToken ct)
    {
        var row = await db.Journals.AsNoTracking().Include(j => j.Lines).SingleOrDefaultAsync(j => j.TenantId == tenantId.Value && j.Id == journalId, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(Journal journal) => tracked.NewJournals.Add(journal);

    public Task<bool> ExistsBySource(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) =>
        db.Journals.AsNoTracking().AnyAsync(j => j.TenantId == tenantId.Value && j.SourceEventId == sourceEventId && j.SourceSeq == seq, ct);

    public async Task<IReadOnlyList<JournalSummary>> List(TenantId tenantId, JournalPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Journals.AsNoTracking().Where(j => j.TenantId == tenantId.Value);
        if (page.From is { } from)
        {
            query = query.Where(j => j.EntryDate >= from);
        }

        if (page.To is { } to)
        {
            query = query.Where(j => j.EntryDate <= to);
        }

        if (page.AccountCode is { Length: > 0 } code)
        {
            query = query.Where(j => j.Lines.Any(l => l.AccountCode == code));
        }

        if (page.BeforeNumber is { } before)
        {
            query = query.Where(j => j.Number < before);
        }

        var rows = await query.OrderByDescending(j => j.Number).Take(page.Take)
            .Select(j => new JournalSummary(j.Id, j.Number, j.EntryDate, j.Description, j.Source, j.SourceKey, j.ReversesJournalId, j.PostedAt))
            .ToListAsync(ct);
        return rows;
    }

    internal static Journal ToDomain(JournalRow r) =>
        Journal.Restore(
            r.Id, new TenantId(r.TenantId), r.Number, r.EntryDate, r.Description, Enum.Parse<JournalSource>(r.Source), r.SourceKey, r.SourceEventId, r.SourceSeq,
            r.ReversesJournalId,
            r.Lines.OrderBy(l => l.LineNo).Select(l => new JournalLine(l.AccountCode, l.Currency, l.Amount, l.RateTry, l.TryAmount, l.Memo)).ToList(),
            AuditMapping.ToAudit(r), r.PostedAt);
}

internal sealed class ReversalRepository(AccountingDbContext db, TrackedAccounting tracked) : IReversalRepository
{
    public async Task<ReversalRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        var row = await db.Reversals.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == requestId, ct);
        if (row is null)
        {
            return null;
        }

        tracked.Reversals[row.Id] = row;
        return ToDomain(row);
    }

    public Task<bool> HasActiveFor(TenantId tenantId, Guid journalId, CancellationToken ct) =>
        db.Reversals.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.JournalId == journalId && (r.Status == "Pending" || r.Status == "Approved"), ct);

    public void Add(ReversalRequest request)
    {
        var row = new ReversalRow { TenantId = request.TenantId.Value, Id = request.Id, JournalId = request.JournalId, EntryDate = request.EntryDate, RequestedAt = request.RequestedAt };
        AuditMapping.Copy(request.RequestAudit, row);
        AuditMapping.CopyDecision(request.Decision, request.DecisionAudit, row);
        db.Reversals.Add(row);
    }

    public void SaveDecision(ReversalRequest request)
    {
        var row = tracked.Reversals[request.Id];
        AuditMapping.CopyDecision(request.Decision, request.DecisionAudit, row);
        row.ReversalJournalId = request.ReversalJournalId;
    }

    public async Task<IReadOnlyList<ReversalRequest>> List(TenantId tenantId, ReversalPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Reversals.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static ReversalRequest ToDomain(ReversalRow r) =>
        ReversalRequest.Restore(r.Id, new TenantId(r.TenantId), r.JournalId, r.EntryDate, AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r), r.ReversalJournalId);
}

internal sealed class MappingRepository(AccountingDbContext db, TrackedAccounting tracked) : IMappingRepository
{
    public async Task<MappingProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct)
    {
        var row = await db.MappingProposals.SingleOrDefaultAsync(m => m.TenantId == tenantId.Value && m.Id == proposalId, ct);
        if (row is null)
        {
            return null;
        }

        tracked.Proposals[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(MappingProposal proposal)
    {
        var m = proposal.Mapping;
        var row = new MappingProposalRow
        {
            TenantId = proposal.TenantId.Value, Id = proposal.Id, RequestedAt = proposal.RequestedAt, SourceKey = m.SourceKey,
            DebitAccount = m.DebitAccount, CreditAccount = m.CreditAccount, TaxRatePercent = m.TaxRatePercent, TaxAccount = m.TaxAccount,
        };
        AuditMapping.Copy(proposal.RequestAudit, row);
        AuditMapping.CopyDecision(proposal.Decision, proposal.DecisionAudit, row);
        db.MappingProposals.Add(row);
    }

    public Task<bool> HasPending(TenantId tenantId, string sourceKey, CancellationToken ct) =>
        db.MappingProposals.AsNoTracking().AnyAsync(m => m.TenantId == tenantId.Value && m.SourceKey == sourceKey && m.Status == "Pending", ct);

    public void SaveDecision(MappingProposal proposal) => AuditMapping.CopyDecision(proposal.Decision, proposal.DecisionAudit, tracked.Proposals[proposal.Id]);

    public async Task<PostingMapping?> Active(TenantId tenantId, string sourceKey, CancellationToken ct)
    {
        var row = await db.MappingProposals.AsNoTracking()
            .Where(m => m.TenantId == tenantId.Value && m.SourceKey == sourceKey && m.Status == "Approved")
            .OrderByDescending(m => m.DecidedAt).ThenByDescending(m => m.Id)
            .FirstOrDefaultAsync(ct);
        return row is null ? null : ToMapping(row);
    }

    public async Task<IReadOnlyList<PostingMapping>> ActiveAll(TenantId tenantId, CancellationToken ct)
    {
        // Anahtar başına en son onaylanan; seçim SQL'de (satır sayısı kaynak anahtarı kataloğu kadardır).
        var rows = await db.MappingProposals.AsNoTracking()
            .Where(m => m.TenantId == tenantId.Value && m.Status == "Approved"
                && !db.MappingProposals.Any(o => o.TenantId == m.TenantId && o.SourceKey == m.SourceKey && o.Status == "Approved"
                    && (o.DecidedAt > m.DecidedAt || (o.DecidedAt == m.DecidedAt && o.Id.CompareTo(m.Id) > 0))))
            .OrderBy(m => m.SourceKey)
            .ToListAsync(ct);
        return rows.Select(ToMapping).ToList();
    }

    public async Task<IReadOnlyList<MappingProposal>> List(TenantId tenantId, MappingPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.MappingProposals.AsNoTracking().Where(m => m.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(m => m.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(m => m.RequestedAt < at || (m.RequestedAt == at && m.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(m => m.RequestedAt).ThenByDescending(m => m.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static PostingMapping ToMapping(MappingProposalRow r) => new(r.SourceKey, r.DebitAccount, r.CreditAccount, r.TaxRatePercent, r.TaxAccount);

    private static MappingProposal ToDomain(MappingProposalRow r) =>
        MappingProposal.Restore(r.Id, new TenantId(r.TenantId), ToMapping(r), AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class SuspenseRepository(AccountingDbContext db, TrackedAccounting tracked) : ISuspenseRepository
{
    public async Task<SuspenseItem?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Suspense.SingleOrDefaultAsync(s => s.TenantId == tenantId.Value && s.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        tracked.Suspense[row.Id] = row;
        return ToDomain(row);
    }

    public Task<bool> Exists(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) =>
        db.Suspense.AsNoTracking().AnyAsync(s => s.TenantId == tenantId.Value && s.SourceEventId == sourceEventId && s.Seq == seq, ct);

    public void Add(SuspenseItem item)
    {
        var row = new SuspenseRow
        {
            TenantId = item.TenantId.Value, Id = item.Id, SourceEventId = item.SourceEventId, Seq = item.Seq, SourceKey = item.SourceKey, Currency = item.Currency,
            Amount = item.Amount, Description = item.Description, OccurredAt = item.OccurredAt, Reason = item.Reason.ToString(), RecordedAt = item.RecordedAt,
            Status = item.Status.ToString(),
        };
        AuditMapping.Copy(item.Audit, row);
        db.Suspense.Add(row);
    }

    public void SaveResolution(SuspenseItem item)
    {
        var row = tracked.Suspense.GetValueOrDefault(item.Id) ?? db.Suspense.Local.Single(s => s.TenantId == item.TenantId.Value && s.Id == item.Id);
        row.Status = item.Status.ToString();
        row.JournalId = item.JournalId;
        row.ResolvedBy = item.ResolveAudit?.Actor.Value;
        row.ResolveTerminal = item.ResolveAudit?.Terminal;
        row.ResolveReasonCode = item.ResolveAudit?.Reason.Value;
        row.ResolveCorrelationId = item.ResolveAudit?.CorrelationId;
        row.ResolvedAt = item.ResolvedAt;
    }

    public async Task<IReadOnlyList<SuspenseItem>> List(TenantId tenantId, SuspensePageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        // Yeniden denemede satırlar güncellenecektir; bu yüzden izlenen (tracked) okunur ve karar için saklanır.
        var query = db.Suspense.Where(s => s.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(s => s.Status == name);
        }

        if (page.AfterAt is { } at && page.AfterId is { } id)
        {
            query = query.Where(s => s.RecordedAt > at || (s.RecordedAt == at && s.Id.CompareTo(id) > 0));
        }

        var rows = await query.OrderBy(s => s.RecordedAt).ThenBy(s => s.Id).Take(page.Take).ToListAsync(ct);
        foreach (var row in rows)
        {
            tracked.Suspense[row.Id] = row;
        }

        return rows.Select(ToDomain).ToList();
    }

    private static SuspenseItem ToDomain(SuspenseRow r) =>
        SuspenseItem.Restore(
            r.Id, new TenantId(r.TenantId), r.SourceEventId, r.Seq, r.SourceKey, r.Currency, r.Amount, r.Description, r.OccurredAt, Enum.Parse<SuspenseReason>(r.Reason),
            AuditMapping.ToAudit(r), r.RecordedAt, Enum.Parse<SuspenseStatus>(r.Status), r.JournalId,
            r.ResolvedBy is { } by && r.ResolveTerminal is not null && r.ResolveReasonCode is not null && r.ResolveCorrelationId is { } c
                ? new AuditContext(new UserId(by), r.ResolveTerminal, ReasonCode.Of(r.ResolveReasonCode), c)
                : null,
            r.ResolvedAt);
}

internal sealed class PeriodRepository(AccountingDbContext db, TrackedAccounting tracked) : IPeriodRepository
{
    public Task<bool> IsClosed(TenantId tenantId, DateOnly date, CancellationToken ct)
    {
        var (year, month) = (date.Year, date.Month);
        return db.PeriodLocks.AsNoTracking().AnyAsync(
            p => p.TenantId == tenantId.Value && p.Year == year && p.Month == month
                && !db.PeriodReopenings.Any(r => r.TenantId == p.TenantId && r.Year == p.Year && r.Month == p.Month && r.Status == "Approved"
                    && !db.PeriodReclosures.Any(c => c.TenantId == r.TenantId && c.ReopeningId == r.Id)), ct);
    }

    public Task<bool> Exists(TenantId tenantId, int year, int month, CancellationToken ct) =>
        db.PeriodLocks.AsNoTracking().AnyAsync(p => p.TenantId == tenantId.Value && p.Year == year && p.Month == month, ct);

    public async Task<PeriodLock?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.PeriodLocks.AsNoTracking().SingleOrDefaultAsync(p => p.TenantId == tenantId.Value && p.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(PeriodLock periodLock)
    {
        var row = new PeriodLockRow { TenantId = periodLock.TenantId.Value, Id = periodLock.Id, Year = periodLock.Year, Month = periodLock.Month, LockedAt = periodLock.LockedAt };
        AuditMapping.Copy(periodLock.Audit, row);
        db.PeriodLocks.Add(row);
        tracked.ClosedPeriods.Add(new ClosedMonth(periodLock.TenantId, periodLock.Year, periodLock.Month, 0));
    }

    public async Task<Guid?> OpenReopeningId(TenantId tenantId, int year, int month, CancellationToken ct) =>
        await db.PeriodReopenings.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.Year == year && r.Month == month && r.Status == "Approved"
                && !db.PeriodReclosures.Any(c => c.TenantId == r.TenantId && c.ReopeningId == r.Id))
            .Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);

    public async Task<PeriodReclosure?> GetReclosure(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var r = await db.PeriodReclosures.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Id == id, ct);
        return r is null ? null : new PeriodReclosure(r.Id, new TenantId(r.TenantId), r.Year, r.Month, r.ReopeningId, r.Generation, AuditMapping.ToAudit(r), r.ClosedAt);
    }

    public async Task<int> LastGeneration(TenantId tenantId, int year, int month, CancellationToken ct) =>
        await db.PeriodReclosures.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.Year == year && r.Month == month).MaxAsync(r => (int?)r.Generation, ct) ?? 0;

    public void AddReclosure(PeriodReclosure reclosure)
    {
        var row = new PeriodReclosureRow
        {
            TenantId = reclosure.TenantId.Value, Id = reclosure.Id, Year = reclosure.Year, Month = reclosure.Month, ReopeningId = reclosure.ReopeningId,
            Generation = reclosure.Generation, ClosedAt = reclosure.At,
        };
        AuditMapping.Copy(reclosure.Audit, row);
        db.PeriodReclosures.Add(row);
        tracked.ClosedPeriods.Add(new ClosedMonth(reclosure.TenantId, reclosure.Year, reclosure.Month, reclosure.Generation));
    }

    public async Task<IReadOnlyList<PeriodLock>> List(TenantId tenantId, int? beforeKey, int take, CancellationToken ct)
    {
        var query = db.PeriodLocks.AsNoTracking().Where(p => p.TenantId == tenantId.Value);
        if (beforeKey is { } key)
        {
            query = query.Where(p => (p.Year * 100) + p.Month < key);
        }

        return (await query.OrderByDescending(p => p.Year).ThenByDescending(p => p.Month).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static PeriodLock ToDomain(PeriodLockRow r) => new(r.Id, new TenantId(r.TenantId), r.Year, r.Month, AuditMapping.ToAudit(r), r.LockedAt);
}

internal sealed class PeriodReopeningRepository(AccountingDbContext db, TrackedAccounting tracked) : IPeriodReopeningRepository
{
    public async Task<PeriodReopening?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.PeriodReopenings.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        tracked.Reopenings[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(PeriodReopening reopening)
    {
        var row = new PeriodReopeningRow { TenantId = reopening.TenantId.Value, Id = reopening.Id, Year = reopening.Year, Month = reopening.Month, RequestedAt = reopening.RequestedAt };
        AuditMapping.Copy(reopening.RequestAudit, row);
        AuditMapping.CopyDecision(reopening.Decision, reopening.DecisionAudit, row);
        db.PeriodReopenings.Add(row);
    }

    public void SaveDecision(PeriodReopening reopening) => AuditMapping.CopyDecision(reopening.Decision, reopening.DecisionAudit, tracked.Reopenings[reopening.Id]);

    public Task<bool> HasPending(TenantId tenantId, int year, int month, CancellationToken ct) =>
        db.PeriodReopenings.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Year == year && r.Month == month && r.Status == "Pending", ct);

    public Task<bool> IsReopened(TenantId tenantId, int year, int month, CancellationToken ct) =>
        db.PeriodReopenings.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Year == year && r.Month == month && r.Status == "Approved", ct);

    public async Task<IReadOnlyList<PeriodReopening>> List(TenantId tenantId, ReopeningPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.PeriodReopenings.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static PeriodReopening ToDomain(PeriodReopeningRow r) =>
        PeriodReopening.Restore(r.Id, new TenantId(r.TenantId), r.Year, r.Month, AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class AccountingOutbox(AccountingDbContext db, IntegrationEventSerializer serializer) : IAccountingOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

internal sealed class AccountingInbox(AccountingDbContext db, IClock clock) : EfInbox<AccountingDbContext>(db, clock), IAccountingInbox;

/// <summary>
/// Tek transaction: yevmiye numaraları (tenant başına boşluksuz sayaç) atanır, yevmiyeler + satırlar + olaylar + inbox birlikte yazılır.
/// Aynı kimlikle/olayla yarışan ikinci yazım tekillik ihlaliyle 409'a çevrilir.
/// </summary>
internal sealed class AccountingUnitOfWork(AccountingDbContext db, TrackedAccounting tracked) : IAccountingUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        var owns = db.Database.CurrentTransaction is null;
        var transaction = owns ? await db.Database.BeginTransactionAsync(ct) : db.Database.CurrentTransaction!;
        try
        {
            if (tracked.ClosedPeriods.Count > 0)
            {
                // Dönem kapatma: bekleyen yevmiye yazımları bitene kadar bekler, sonrası yazımlar kapalı dönem tetikleyicisine takılır; özet eksiksiz olur.
                await db.Database.ExecuteSqlRawAsync("LOCK TABLE accounting.journals IN SHARE MODE", ct);
            }

            foreach (var journal in tracked.NewJournals.ToList())
            {
                journal.AssignNumber(await NextNumber(journal.TenantId, ct));
                db.Journals.Add(ToRow(journal));
            }

            tracked.NewJournals.Clear();
            await db.SaveChangesAsync(ct);
            foreach (var closed in tracked.ClosedPeriods.ToList())
            {
                await SnapshotPeriod(closed, ct);
            }

            tracked.ClosedPeriods.Clear();
            if (owns)
            {
                await transaction.CommitAsync(ct);
            }
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Muhasebe kaydı başka bir kullanıcı tarafından değiştirildi.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda başka bir istekle yazıldı.", e);
        }
        finally
        {
            if (owns)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    /// <summary>Kapanan ayın hesap + para birimi bazında NET hareketi (append-only özet). Kapalı ay değişmediği için özet her zaman doğrudur; raporlar açılışı buradan okur.</summary>
    private async Task SnapshotPeriod(ClosedMonth period, CancellationToken ct)
    {
        var start = new DateOnly(period.Year, period.Month, 1);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO accounting.period_balances (tenant_id, year, month, generation, account_code, currency, amount, try_amount)
            SELECT l.tenant_id, {period.Year}, {period.Month}, {period.Generation}, l.account_code, l.currency, SUM(l.amount), SUM(l.try_amount)
            FROM accounting.journals j
            JOIN accounting.journal_lines l ON l.tenant_id = j.tenant_id AND l.journal_id = j.id
            WHERE j.tenant_id = {period.TenantId.Value} AND j.entry_date >= {start} AND j.entry_date < {start.AddMonths(1)}
            GROUP BY l.tenant_id, l.account_code, l.currency
            HAVING SUM(l.amount) <> 0 OR SUM(l.try_amount) <> 0
            """, ct);
    }

    private async Task<long> NextNumber(TenantId tenantId, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = "INSERT INTO accounting.journal_counters (tenant_id, last_number) VALUES (@t, 1) "
            + "ON CONFLICT (tenant_id) DO UPDATE SET last_number = accounting.journal_counters.last_number + 1 RETURNING last_number";
        command.Parameters.Add(new NpgsqlParameter("t", tenantId.Value));
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private static JournalRow ToRow(Journal j)
    {
        var row = new JournalRow
        {
            TenantId = j.TenantId.Value, Id = j.Id, Number = j.Number, EntryDate = j.EntryDate, Description = j.Description, Source = j.Source.ToString(),
            SourceKey = j.SourceKey, SourceEventId = j.SourceEventId, SourceSeq = j.SourceSeq, ReversesJournalId = j.ReversesJournalId, PostedAt = j.PostedAt,
            Lines = j.Lines.Select((l, i) => new JournalLineRow
            {
                TenantId = j.TenantId.Value, JournalId = j.Id, LineNo = i + 1, AccountCode = l.AccountCode, Currency = l.Currency, Amount = l.Amount,
                RateTry = l.RateTry, TryAmount = l.TryAmount, Memo = l.Memo,
            }).ToList(),
        };
        AuditMapping.Copy(j.Audit, row);
        return row;
    }
}

/// <summary>
/// Raporlar için tutarlı okuma: tek RepeatableRead işlemde (Spec 036 KK4). Dönem kilitli (kapanmış) aylar için açılış bakiyesi append-only
/// <c>period_balances</c> özetinden okunur; yalnız açık aylardaki ve aralık içindeki satırlar canlı taranır (defter büyüdükçe doğrusal yavaşlamaz).
/// </summary>
internal sealed class ReportReader(AccountingDbContext db) : IReportReader
{
    private const string Sql = """
        WITH snap AS (
            SELECT b.account_code, b.currency, SUM(b.amount) AS amount, SUM(b.try_amount) AS try_amount
            FROM accounting.period_balances b
            WHERE b.tenant_id = @tenant AND (b.year * 100 + b.month) = ANY(@closed)
                AND b.generation = (SELECT max(m.generation) FROM accounting.period_balances m WHERE m.tenant_id = b.tenant_id AND m.year = b.year AND m.month = b.month)
            GROUP BY b.account_code, b.currency),
        live AS (
            SELECT l.account_code, l.currency,
                COALESCE(SUM(l.amount) FILTER (WHERE j.entry_date < @from), 0) AS opening,
                COALESCE(SUM(l.try_amount) FILTER (WHERE j.entry_date < @from), 0) AS opening_try,
                COALESCE(SUM(l.amount) FILTER (WHERE j.entry_date >= @from AND l.amount > 0), 0) AS debit,
                COALESCE(-SUM(l.amount) FILTER (WHERE j.entry_date >= @from AND l.amount < 0), 0) AS credit,
                COALESCE(SUM(l.try_amount) FILTER (WHERE j.entry_date >= @from AND l.amount > 0), 0) AS debit_try,
                COALESCE(-SUM(l.try_amount) FILTER (WHERE j.entry_date >= @from AND l.amount < 0), 0) AS credit_try
            FROM unnest(@range_from, @range_to) AS r(f, t)
            JOIN accounting.journals j ON j.tenant_id = @tenant AND j.entry_date BETWEEN r.f AND r.t
            JOIN accounting.journal_lines l ON l.tenant_id = j.tenant_id AND l.journal_id = j.id
            GROUP BY l.account_code, l.currency),
        keys AS (SELECT account_code, currency FROM snap UNION SELECT account_code, currency FROM live)
        SELECT k.account_code, a.name, a.kind, k.currency,
            COALESCE(s.amount, 0) + COALESCE(v.opening, 0), COALESCE(s.try_amount, 0) + COALESCE(v.opening_try, 0),
            COALESCE(v.debit, 0), COALESCE(v.credit, 0), COALESCE(v.debit_try, 0), COALESCE(v.credit_try, 0)
        FROM keys k
        JOIN accounting.accounts a ON a.tenant_id = @tenant AND a.code = k.account_code
        LEFT JOIN snap s ON s.account_code = k.account_code AND s.currency = k.currency
        LEFT JOIN live v ON v.account_code = k.account_code AND v.currency = k.currency
        """;

    public async Task<IReadOnlyList<BalanceRow>> Balances(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var closed = await ClosedMonthsBefore(connection, transaction, tenantId, from, to, ct);
        var (rangeFrom, rangeTo) = LiveRanges(closed, to);

        await using var command = new NpgsqlCommand(Sql, connection, (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.AddWithValue("tenant", tenantId.Value);
        command.Parameters.AddWithValue("from", from);
        command.Parameters.Add(new NpgsqlParameter("closed", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Integer) { Value = closed.Select(m => (m.Year * 100) + m.Month).ToArray() });
        command.Parameters.Add(new NpgsqlParameter("range_from", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Date) { Value = rangeFrom });
        command.Parameters.Add(new NpgsqlParameter("range_to", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Date) { Value = rangeTo });
        var rows = new List<BalanceRow>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new BalanceRow(
                    reader.GetString(0), reader.GetString(1), Enum.Parse<AccountKind>(reader.GetString(2)), reader.GetString(3),
                    reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.GetDecimal(8), reader.GetDecimal(9)));
            }
        }

        await transaction.CommitAsync(ct);
        return rows;
    }

    /// <summary>Tamamı <c>from</c> tarihinden önce kalan ve <c>to</c>'yu aşmayan kilitli aylar (özetle okunacaklar).</summary>
    private static async Task<List<(int Year, int Month)>> ClosedMonthsBefore(
        NpgsqlConnection connection, IDbContextTransaction transaction, TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "SELECT l.year, l.month FROM accounting.period_locks l WHERE l.tenant_id = @tenant "
            + "AND NOT EXISTS (SELECT 1 FROM accounting.period_reopenings r WHERE r.tenant_id = l.tenant_id AND r.year = l.year AND r.month = l.month AND r.status = 'Approved' "
            + "AND NOT EXISTS (SELECT 1 FROM accounting.period_reclosures c WHERE c.tenant_id = r.tenant_id AND c.reopening_id = r.id)) ORDER BY l.year, l.month", connection, (NpgsqlTransaction)transaction.GetDbTransaction());
        command.Parameters.AddWithValue("tenant", tenantId.Value);
        var months = new List<(int, int)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var (year, month) = (reader.GetInt32(0), reader.GetInt32(1));
            var last = new DateOnly(year, month, 1).AddMonths(1).AddDays(-1);
            if (last < from && last <= to)
            {
                months.Add((year, month));
            }
        }

        return months;
    }

    /// <summary>Kilitli aylar çıkarılmış, (−∞, to] aralığının ayrık tarih dilimleri (canlı taranacak yerler).</summary>
    private static (DateOnly[] From, DateOnly[] To) LiveRanges(List<(int Year, int Month)> closed, DateOnly to)
    {
        var (froms, tos) = (new List<DateOnly>(), new List<DateOnly>());
        var cursor = DateOnly.MinValue;
        foreach (var (year, month) in closed)
        {
            var first = new DateOnly(year, month, 1);
            if (first > cursor)
            {
                froms.Add(cursor);
                tos.Add(first.AddDays(-1));
            }

            cursor = first.AddMonths(1);
        }

        if (cursor <= to)
        {
            froms.Add(cursor);
            tos.Add(to);
        }

        return (froms.ToArray(), tos.ToArray());
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<AccountingDbContext>
{
    public AccountingDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AccountingDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", AccountingDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
