using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Ports;

public sealed record EmployeePageRequest(
    EmployeeStatus? Status, string? NamePrefix, string? EmployeeNumber, IdentityDocumentType? DocumentType, string? DocumentNumber, long? AfterSequence, int Take);

public sealed record EmployeeSummary(Guid Id, string Number, string FirstName, string LastName, EmployeeStatus Status, long Sequence);

/// <summary>Personel ve sözleşme geçmişi (aynı sınır). Okuma + yazma aynı unit of work'te kaydedilir.</summary>
public interface IEmployeeRepository
{
    Task<Employee?> Get(TenantId tenantId, EmployeeId id, CancellationToken ct);

    void Add(Employee employee);

    /// <summary>Okunan personelin değişen alanlarını aynı unit of work içinde yazar.</summary>
    void Save(Employee employee);

    Task<long> NextSequence(TenantId tenantId, CancellationToken ct);

    Task<bool> DocumentInUse(TenantId tenantId, IdentityDocumentType type, string documentNumber, EmployeeId? except, CancellationToken ct);

    /// <summary>Seçim arama: aktif personel; ad/soyad başlangıcı veya personel numarası başlangıcı; sıraya göre imleçli; Take+1 satır döner.</summary>
    Task<IReadOnlyList<EmployeeSummary>> Lookup(TenantId tenantId, string? term, long? afterSequence, int take, CancellationToken ct);

    /// <summary>Numaraya göre artan, imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<EmployeeSummary>> List(TenantId tenantId, EmployeePageRequest page, CancellationToken ct);

    /// <summary>Verilenlerden aktif (işten çıkmamış) olanların numaraları; yoksa/çıkmışsa sonuçta yer almaz.</summary>
    Task<IReadOnlyDictionary<EmployeeId, string>> ActiveNumbers(TenantId tenantId, IReadOnlyCollection<EmployeeId> ids, CancellationToken ct);

    /// <summary>Oyuncu kaydı başka bir personele bağlı mı.</summary>
    Task<bool> PlayerLinkedElsewhere(TenantId tenantId, Guid playerId, EmployeeId except, CancellationToken ct);

    void AddContract(EmploymentContract contract);

    /// <summary>Başlangıca göre yeniden eskiye (yeni olan önce); en çok take satır.</summary>
    Task<IReadOnlyList<EmploymentContract>> Contracts(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct);

    Task<EmploymentContract?> FirstContract(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    /// <summary>Başlangıcı today'i geçmeyen, bitişi geçmemiş en yeni sözleşme.</summary>
    Task<EmploymentContract?> CurrentContract(TenantId tenantId, EmployeeId employeeId, DateOnly today, CancellationToken ct);
}

/// <summary>İşe alım kontrolü (Spec 040 KK3: kara liste). Varsayılan gerçekleme hepsine izin verir.</summary>
public interface IHiringGuard
{
    Task<Result> CanHire(TenantId tenantId, IdentityDocumentType type, string documentNumber, CancellationToken ct);
}

/// <summary>Özlük belge dosyası deposu. Yalnızca şifrelenmiş bayt alır; adaptörler Infrastructure'dadır.</summary>
public interface IEmployeeDocumentStore
{
    Task Save(string key, byte[] encryptedContent, CancellationToken ct);

    Task<byte[]?> Read(string key, CancellationToken ct);

    Task Delete(string key, CancellationToken ct);
}

public interface IEmployeeDocumentRepository
{
    void Add(EmployeeDocument document);

    Task<EmployeeDocument?> Get(TenantId tenantId, EmployeeId employeeId, Guid documentId, CancellationToken ct);

    void SaveArchive(EmployeeDocument document);

    Task<IReadOnlyList<EmployeeDocument>> List(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct);

    Task<bool> RowExists(TenantId tenantId, Guid documentId, CancellationToken ct);
}

public sealed record ExpiringCredential(Credential Credential, string EmployeeNumber);

public interface ICredentialRepository
{
    void Add(Credential credential);

    Task<Credential?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<IReadOnlyList<Credential>> List(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct);

    /// <summary>Aktif personelin, aynı türde daha geç bitişlisi olmayan, bitişi upTo'ya kadar olan belgeleri; kimliğe göre artan imleçli; filtre SQL'de.</summary>
    Task<IReadOnlyList<ExpiringCredential>> ExpiringCurrent(TenantId tenantId, DateOnly upTo, Guid? afterId, int take, CancellationToken ct);

    /// <summary>Verilen belgelere daha önce yazılmış (belge, eşik) uyarıları.</summary>
    Task<IReadOnlySet<(Guid CredentialId, int Threshold)>> WarningsSent(TenantId tenantId, IReadOnlyCollection<Guid> credentialIds, CancellationToken ct);

    void AddWarning(TenantId tenantId, Guid credentialId, int threshold, Guid eventId, DateTimeOffset at);
}

public interface IHrOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface IHrUnitOfWork : IUnitOfWork;

/// <summary>Yasal asgari saklama süresi (iş sonu tarihinden itibaren yıl); sahip kararıyla yapılandırılır, boşsa anonimleştirme reddedilir (Spec 054 KK2).</summary>
public sealed record HrRetentionOptions(int? AnonymizationRetentionYears);

public interface IEmployeeAnonymizationRepository
{
    Task<EmployeeAnonymization?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<bool> HasPending(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    void Add(EmployeeAnonymization request);

    void SaveDecision(EmployeeAnonymization request);

    Task<IReadOnlyList<EmployeeAnonymization>> ListForEmployee(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);
}

/// <summary>
/// Personel anonimleştirmesinde, aynı işlemde çalışana bağlı kişisel veriyi maskeler (Spec 054 KK2): işe alınan aday satırları (ad, iletişim), belge dosya adı,
/// serbest metinler (performans yorumu, disiplin açıklaması, oyun yasağı nedeni). Satır silinmez. BİLEREK KALANLAR (yasal saklama/değer kaydı): sözleşme, bordro
/// (satır, avans, kesinti, tronc, koşu), devam, izin, mesai, nitelik, kart ve geçmiş denetim olayları; bunlar yalnız personel kimliği ve numarasıyla ilişkilidir.
/// </summary>
public interface IEmployeeDataEraser
{
    /// <summary>Maskelemeyi unit of work'ün Commit'ine ekler (anonimleşen personel satırıyla aynı işlem) ve diskten silinecek belge dosyası anahtarlarını döner.</summary>
    Task<IReadOnlyList<string>> Schedule(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);
}
