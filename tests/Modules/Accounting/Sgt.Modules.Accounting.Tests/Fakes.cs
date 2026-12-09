using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;
using Sgt.Modules.Configuration.Contracts;

namespace Sgt.Modules.Accounting.Tests;

internal sealed class FixedClock : IClock
{
    public DateTimeOffset UtcNow => T.Now;
}

internal sealed class FakeUnitOfWork : IAccountingUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeOutbox : IAccountingOutbox
{
    public List<IIntegrationEvent> Events { get; } = [];

    public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
}

internal sealed class FakeInbox : IAccountingInbox
{
    private readonly HashSet<(Guid, string)> _done = [];

    public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_done.Contains((eventId, handler)));

    public void MarkProcessed(Guid eventId, string handler) => _done.Add((eventId, handler));
}

internal sealed class FakeRates : IExchangeRateQuery
{
    public Dictionary<string, ExchangeRateDto> Rates { get; } = new() { ["EUR"] = new("EUR", 38m, 39m, T.Now.AddDays(-1)) };

    public Task<ExchangeRateDto?> RateAt(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct) => Task.FromResult(Rates.GetValueOrDefault(currency));
}

internal sealed class FakeAccounts : IAccountRepository
{
    public Dictionary<string, Account> Items { get; } = [];

    public Task<Account?> Get(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(code));

    public void Add(Account account) => Items[account.Code] = account;

    public void SaveDeactivation(Account account) => Items[account.Code] = account;

    public Task<IReadOnlyList<Account>> List(TenantId tenantId, AccountPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Account>>(Items.Values.Where(a => (page.AfterCode is null || string.CompareOrdinal(a.Code, page.AfterCode) > 0) && (!page.ActiveOnly || a.IsActive))
            .OrderBy(a => a.Code, StringComparer.Ordinal).Take(page.Take).ToList());

    public Task<IReadOnlySet<string>> ExistingCodes(TenantId tenantId, IReadOnlyCollection<string> codes, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>>(codes.Where(Items.ContainsKey).ToHashSet());

    public Task<IReadOnlySet<string>> ActiveCodes(TenantId tenantId, IReadOnlyCollection<string> codes, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>>(codes.Where(c => Items.TryGetValue(c, out var a) && a.IsActive).ToHashSet());

    public void Seed(params (string Code, AccountKind Kind)[] accounts)
    {
        foreach (var (code, kind) in accounts)
        {
            Items[code] = Account.Restore(T.Tenant, code, $"Hesap {code}", kind, true, T.Audit(), T.Now);
        }
    }
}

internal sealed class FakeJournals : IJournalRepository
{
    public Dictionary<Guid, Journal> Items { get; } = [];

    public Task<Journal?> Get(TenantId tenantId, Guid journalId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(journalId));

    public void Add(Journal journal)
    {
        journal.AssignNumber(Items.Count + 1);
        Items[journal.Id] = journal;
    }

    public Task<bool> ExistsBySource(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(j => j.SourceEventId == sourceEventId && j.SourceSeq == seq));

    public Task<IReadOnlyList<JournalSummary>> List(TenantId tenantId, JournalPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<JournalSummary>>(Items.Values.Where(j => page.BeforeNumber is null || j.Number < page.BeforeNumber).OrderByDescending(j => j.Number).Take(page.Take)
            .Select(j => new JournalSummary(j.Id, j.Number, j.EntryDate, j.Description, j.Source.ToString(), j.SourceKey, j.ReversesJournalId, j.PostedAt)).ToList());
}

internal sealed class FakePeriods : IPeriodRepository
{
    public List<PeriodLock> Locks { get; } = [];

    /// <summary>Onaylı ve henüz yeniden kapatılmamış açmalar (dönem → talep kimliği).</summary>
    public Dictionary<(int Year, int Month), Guid> Reopened { get; } = [];

    public List<PeriodReclosure> Reclosures { get; } = [];

    public Task<bool> IsClosed(TenantId tenantId, DateOnly date, CancellationToken ct) => Task.FromResult(Locks.Any(l => l.Covers(date)) && !Reopened.ContainsKey((date.Year, date.Month)));

    public Task<Guid?> OpenReopeningId(TenantId tenantId, int year, int month, CancellationToken ct) =>
        Task.FromResult(Reopened.TryGetValue((year, month), out var id) ? (Guid?)id : null);

    public Task<PeriodReclosure?> GetReclosure(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Reclosures.FirstOrDefault(r => r.Id == id));

    public Task<int> LastGeneration(TenantId tenantId, int year, int month, CancellationToken ct) =>
        Task.FromResult(Reclosures.Where(r => r.Year == year && r.Month == month).Select(r => r.Generation).DefaultIfEmpty(0).Max());

    public void AddReclosure(PeriodReclosure reclosure)
    {
        Reclosures.Add(reclosure);
        Reopened.Remove((reclosure.Year, reclosure.Month));
    }

    public Task<bool> Exists(TenantId tenantId, int year, int month, CancellationToken ct) => Task.FromResult(Locks.Any(l => l.Year == year && l.Month == month));

    public Task<PeriodLock?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Locks.FirstOrDefault(l => l.Id == id));

    public void Add(PeriodLock periodLock) => Locks.Add(periodLock);

    public Task<IReadOnlyList<PeriodLock>> List(TenantId tenantId, int? beforeKey, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PeriodLock>>(Locks.Where(l => beforeKey is null || (l.Year * 100) + l.Month < beforeKey).OrderByDescending(l => (l.Year * 100) + l.Month).Take(take).ToList());
}

internal sealed class FakeReopenings(FakePeriods periods) : IPeriodReopeningRepository
{
    public Dictionary<Guid, PeriodReopening> Items { get; } = [];

    public Task<PeriodReopening?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

    public void Add(PeriodReopening reopening) => Items[reopening.Id] = reopening;

    public void SaveDecision(PeriodReopening reopening)
    {
        Items[reopening.Id] = reopening;
        if (reopening.Decision.Status == DecisionStatus.Approved)
        {
            periods.Reopened[(reopening.Year, reopening.Month)] = reopening.Id;
        }
    }

    public Task<bool> HasPending(TenantId tenantId, int year, int month, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(r => r.Year == year && r.Month == month && r.Decision.IsPending));

    public Task<bool> IsReopened(TenantId tenantId, int year, int month, CancellationToken ct) => Task.FromResult(periods.Reopened.ContainsKey((year, month)));

    public Task<IReadOnlyList<PeriodReopening>> List(TenantId tenantId, ReopeningPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PeriodReopening>>(Items.Values.Where(r => page.Status is null || r.Decision.Status == page.Status).Take(page.Take).ToList());
}

internal sealed class FakeReversals : IReversalRepository
{
    public Dictionary<Guid, ReversalRequest> Items { get; } = [];

    public Task<ReversalRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(requestId));

    public Task<bool> HasActiveFor(TenantId tenantId, Guid journalId, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(r => r.JournalId == journalId && r.Decision.Status != DecisionStatus.Rejected));

    public void Add(ReversalRequest request) => Items[request.Id] = request;

    public void SaveDecision(ReversalRequest request) => Items[request.Id] = request;

    public Task<IReadOnlyList<ReversalRequest>> List(TenantId tenantId, ReversalPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ReversalRequest>>(Items.Values.OrderByDescending(r => r.RequestedAt).Take(page.Take).ToList());
}

internal sealed class FakeMappings : IMappingRepository
{
    public Dictionary<Guid, MappingProposal> Items { get; } = [];

    public Task<MappingProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(proposalId));

    public void Add(MappingProposal proposal) => Items[proposal.Id] = proposal;

    public Task<bool> HasPending(TenantId tenantId, string sourceKey, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(p => p.Mapping.SourceKey == sourceKey && p.Decision.IsPending));

    public void SaveDecision(MappingProposal proposal) => Items[proposal.Id] = proposal;

    public Task<PostingMapping?> Active(TenantId tenantId, string sourceKey, CancellationToken ct) =>
        Task.FromResult(Items.Values.Where(p => p.Mapping.SourceKey == sourceKey && p.Decision.Status == DecisionStatus.Approved).Select((p, i) => (p, i))
            .OrderByDescending(x => x.p.Decision.DecidedAt).ThenByDescending(x => x.i).Select(x => x.p.Mapping).FirstOrDefault());

    public Task<IReadOnlyList<PostingMapping>> ActiveAll(TenantId tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PostingMapping>>(Items.Values.Where(p => p.Decision.Status == DecisionStatus.Approved).Select(p => p.Mapping).ToList());

    public Task<IReadOnlyList<MappingProposal>> List(TenantId tenantId, MappingPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MappingProposal>>(Items.Values.Take(page.Take).ToList());
}

internal sealed class FakeSuspense : ISuspenseRepository
{
    public Dictionary<Guid, SuspenseItem> Items { get; } = [];

    public Task<SuspenseItem?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

    public Task<bool> Exists(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(i => i.SourceEventId == sourceEventId && i.Seq == seq));

    public void Add(SuspenseItem item) => Items[item.Id] = item;

    public void SaveResolution(SuspenseItem item) => Items[item.Id] = item;

    /// <summary>Gerçek depo gibi durum filtresi uygular; true ise filtre yok sayılır (tutarsız liste senaryosu).</summary>
    public bool IgnoreStatusFilter { get; set; }

    public Task<IReadOnlyList<SuspenseItem>> List(TenantId tenantId, SuspensePageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SuspenseItem>>(Items.Values
            .Where(i => IgnoreStatusFilter || page.Status is null || i.Status == page.Status)
            .Where(i => page.AfterAt is not { } at || page.AfterId is not { } id || i.RecordedAt > at || (i.RecordedAt == at && i.Id.CompareTo(id) > 0))
            .OrderBy(i => i.RecordedAt).ThenBy(i => i.Id).Take(page.Take).ToList());
}

internal sealed class FakeReader(params BalanceRow[] rows) : IReportReader
{
    public Task<IReadOnlyList<BalanceRow>> Balances(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct) => Task.FromResult<IReadOnlyList<BalanceRow>>(rows);
}
