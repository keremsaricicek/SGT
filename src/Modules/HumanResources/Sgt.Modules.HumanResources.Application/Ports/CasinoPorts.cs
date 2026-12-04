using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Ports;

/// <summary>Casino/gelişim listeleri için ortak imleçli istek (yeniden eskiye; zaman + kimlik; filtre SQL'de; Take+1 satır döner). İlgisiz alanlar yok sayılır.</summary>
public sealed record RecordPageRequest(EmployeeId? EmployeeId, Guid? CandidateId, bool? Active, CandidateStage? Stage, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

/// <summary>Oyuncu kaydı var mı (CasinoPlayer.Contracts üzerinden; İK oyuncu tablosuna erişmez).</summary>
public interface IPlayerDirectory
{
    Task<bool> Exists(TenantId tenantId, Guid playerId, CancellationToken ct);
}

public interface IGamingBanRepository
{
    Task<GamingBan?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<bool> ActiveExists(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    Task<GamingBan?> ActiveFor(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    void Add(GamingBan ban);

    void SaveRemoval(GamingBan ban);

    Task<IReadOnlyList<GamingBan>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct);
}

public interface IBlacklistRepository
{
    Task<StaffBlacklistEntry?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Aynı kimlikle (tür + kör indeks) etkin kayıt var mı.</summary>
    Task<bool> ActiveExists(TenantId tenantId, IdentityDocumentType type, string documentNumber, CancellationToken ct);

    void Add(StaffBlacklistEntry entry);

    void SaveRemoval(StaffBlacklistEntry entry);

    Task<IReadOnlyList<StaffBlacklistEntry>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct);
}

public interface IBackgroundCheckRepository
{
    Task<BackgroundCheck?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(BackgroundCheck check);

    Task<IReadOnlyList<BackgroundCheck>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct);
}

public interface IPerformanceRepository
{
    Task<PerformanceReview?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(PerformanceReview review);

    Task<IReadOnlyList<PerformanceReview>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct);
}

public interface IDisciplineRepository
{
    Task<DisciplineRecord?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(DisciplineRecord record);

    Task<IReadOnlyList<DisciplineRecord>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct);
}

public interface ICandidateRepository
{
    Task<Candidate?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Adayı ve başvuru satırını (Seq 1) ekler.</summary>
    void Add(Candidate candidate);

    /// <summary>Okunan adayın aşama/revizyon/işe alım alanlarını ve yeni geçmiş satırını yazar.</summary>
    void SaveStageChange(Candidate candidate, CandidateStageChange change);

    Task<IReadOnlyList<CandidateStageChange>> History(TenantId tenantId, Guid candidateId, int take, CancellationToken ct);

    Task<IReadOnlyList<Candidate>> List(TenantId tenantId, RecordPageRequest page, CancellationToken ct);
}
