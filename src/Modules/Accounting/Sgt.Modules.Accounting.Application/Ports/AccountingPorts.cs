using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Ports;

public sealed record AccountPageRequest(string? AfterCode, bool ActiveOnly, int Take);

public interface IAccountRepository
{
    Task<Account?> Get(TenantId tenantId, string code, CancellationToken ct);

    void Add(Account account);

    /// <summary>Pasife alma (aynı unit of work içinde yazılır).</summary>
    void SaveDeactivation(Account account);

    /// <summary>Koda göre artan, imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<Account>> List(TenantId tenantId, AccountPageRequest page, CancellationToken ct);

    /// <summary>Verilen kodlardan kayıtlı olanlar.</summary>
    Task<IReadOnlySet<string>> ExistingCodes(TenantId tenantId, IReadOnlyCollection<string> codes, CancellationToken ct);

    /// <summary>Verilen kodlardan aktif olanlar.</summary>
    Task<IReadOnlySet<string>> ActiveCodes(TenantId tenantId, IReadOnlyCollection<string> codes, CancellationToken ct);
}

public sealed record JournalPageRequest(DateOnly? From, DateOnly? To, string? AccountCode, long? BeforeNumber, int Take);

public sealed record JournalSummary(
    Guid Id, long Number, DateOnly EntryDate, string Description, string Source, string? SourceKey, Guid? ReversesJournalId, DateTimeOffset PostedAt);

public interface IJournalRepository
{
    Task<Journal?> Get(TenantId tenantId, Guid journalId, CancellationToken ct);

    void Add(Journal journal);

    /// <summary>Otomatik kaydın tekrar kararı: (tenant, kaynak olay, sıra) UNIQUE indeksine dayanır; elle/ters kayıt bu anahtarı taşımaz.</summary>
    Task<bool> ExistsBySource(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct);

    /// <summary>Yevmiye numarasına göre azalan, imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<JournalSummary>> List(TenantId tenantId, JournalPageRequest page, CancellationToken ct);
}

public sealed record ReversalPageRequest(DecisionStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IReversalRepository
{
    Task<ReversalRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct);

    /// <summary>Yevmiye için bekleyen veya onaylanmış talep var mı.</summary>
    Task<bool> HasActiveFor(TenantId tenantId, Guid journalId, CancellationToken ct);

    void Add(ReversalRequest request);

    void SaveDecision(ReversalRequest request);

    Task<IReadOnlyList<ReversalRequest>> List(TenantId tenantId, ReversalPageRequest page, CancellationToken ct);
}

public sealed record MappingPageRequest(DecisionStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IMappingRepository
{
    Task<MappingProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(MappingProposal proposal);

    Task<bool> HasPending(TenantId tenantId, string sourceKey, CancellationToken ct);

    void SaveDecision(MappingProposal proposal);

    /// <summary>Anahtarın yürürlükteki (en son onaylanan) eşlemesi; yoksa null.</summary>
    Task<PostingMapping?> Active(TenantId tenantId, string sourceKey, CancellationToken ct);

    /// <summary>Tüm yürürlükteki eşlemeler (kaynak anahtarı kataloğu kadar, sınırlı).</summary>
    Task<IReadOnlyList<PostingMapping>> ActiveAll(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<MappingProposal>> List(TenantId tenantId, MappingPageRequest page, CancellationToken ct);
}

public sealed record SuspensePageRequest(SuspenseStatus? Status, DateTimeOffset? AfterAt, Guid? AfterId, int Take);

public interface ISuspenseRepository
{
    Task<SuspenseItem?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<bool> Exists(TenantId tenantId, Guid sourceEventId, int seq, CancellationToken ct);

    void Add(SuspenseItem item);

    void SaveResolution(SuspenseItem item);

    /// <summary>Kayıt zamanına göre (eskiden yeniye) imleçli; Take+1 satır döner.</summary>
    Task<IReadOnlyList<SuspenseItem>> List(TenantId tenantId, SuspensePageRequest page, CancellationToken ct);
}

public sealed record ReopeningPageRequest(DecisionStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IPeriodReopeningRepository
{
    Task<PeriodReopening?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(PeriodReopening reopening);

    void SaveDecision(PeriodReopening reopening);

    Task<bool> HasPending(TenantId tenantId, int year, int month, CancellationToken ct);

    /// <summary>Dönem için onaylanmış yeniden açma var mı (etkin açık).</summary>
    Task<bool> IsReopened(TenantId tenantId, int year, int month, CancellationToken ct);

    Task<IReadOnlyList<PeriodReopening>> List(TenantId tenantId, ReopeningPageRequest page, CancellationToken ct);
}

public interface IPeriodRepository
{
    /// <summary>Kilitli VE yeniden açılmamış (etkin kapalı).</summary>
    Task<bool> IsClosed(TenantId tenantId, DateOnly date, CancellationToken ct);

    Task<bool> Exists(TenantId tenantId, int year, int month, CancellationToken ct);

    Task<PeriodLock?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(PeriodLock periodLock);

    /// <summary>Onaylanmış ve henüz yeniden kapatılmamış açma talebinin kimliği (dönem etkin açıksa); yoksa null.</summary>
    Task<Guid?> OpenReopeningId(TenantId tenantId, int year, int month, CancellationToken ct);

    Task<PeriodReclosure?> GetReclosure(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Dönemin son kapanış nesli (yalnız ilk kilit varsa 0).</summary>
    Task<int> LastGeneration(TenantId tenantId, int year, int month, CancellationToken ct);

    /// <summary>Kilit yazımıyla aynı işlemde yeni nesil bakiye özeti üretilir.</summary>
    void AddReclosure(PeriodReclosure reclosure);

    /// <summary>(yıl, ay) azalan, imleçli; beforeKey = yıl*100+ay; Take+1 satır döner.</summary>
    Task<IReadOnlyList<PeriodLock>> List(TenantId tenantId, int? beforeKey, int take, CancellationToken ct);
}

public interface IAccountingOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface IAccountingInbox : IInbox
{
}

public interface IAccountingUnitOfWork : IUnitOfWork;

/// <summary>Bir hesap + para birimi için dönem özeti. Debit/Credit mutlak toplamlar; Opening işaretli (borç +). Try* TRY karşılıkları.</summary>
public sealed record BalanceRow(
    string AccountCode, string AccountName, AccountKind Kind, string Currency,
    decimal Opening, decimal OpeningTry, decimal Debit, decimal Credit, decimal DebitTry, decimal CreditTry);

/// <summary>Raporlar için tutarlı okuma: tek RepeatableRead işlemde tarih aralıklı toplamlar (Spec 036 KK4).</summary>
public interface IReportReader
{
    /// <summary>Opening: entryDate &lt; from; Debit/Credit: from ≤ entryDate ≤ to. Filtre ve gruplama SQL'de.</summary>
    Task<IReadOnlyList<BalanceRow>> Balances(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);
}
