using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Ports;

public interface ILoyaltyAccountRepository
{
    Task<LoyaltyAccount?> Get(TenantId tenantId, Guid playerId, CancellationToken ct);

    void Add(LoyaltyAccount account);
}

public interface IApprovalRequestRepository
{
    Task<CompRequest?> GetComp(TenantId tenantId, Guid requestId, CancellationToken ct);

    Task<PointsAdjustmentRequest?> GetAdjustment(TenantId tenantId, Guid requestId, CancellationToken ct);

    void Add(CompRequest request);

    void Add(PointsAdjustmentRequest request);
}

public interface IEarningRuleStore
{
    /// <summary>Tanımlı kural yoksa varsayılan (100 TRY = 1 puan).</summary>
    Task<EarningRule> Current(TenantId tenantId, CancellationToken ct);

    /// <summary>Kuralı kaydeder ve değişikliği denetime yazar.</summary>
    void Save(EarningRule rule, AuditContext audit);
}

public interface ILoyaltyInbox : IInbox
{
}

public interface ILoyaltyUnitOfWork : IUnitOfWork
{
}

public interface IDirectCompRepository
{
    Task<DirectComp?> Get(TenantId tenantId, Guid compId, CancellationToken ct);

    void Add(DirectComp comp);

    /// <summary>
    /// Verenin o iş günü Pending + etkin (Granted/Approved) comp TRY toplamı (Rejected hariç); filtre SQL'de.
    /// excludeCompId: onaylanan comp kendini iki kez saymasın.
    /// </summary>
    Task<decimal> CommittedTotalTry(TenantId tenantId, UserId giver, BusinessDay day, Guid? excludeCompId, CancellationToken ct);

    /// <summary>
    /// (tenant, veren, gün) için işlem boyunca süren kilit alır; limit okuma ile yazma arasındaki yarışı serileştirir.
    /// Kilit Commit (veya kapsam sonu) ile bırakılır.
    /// </summary>
    Task LockGiverDay(TenantId tenantId, UserId giver, BusinessDay day, CancellationToken ct);
}

public sealed record DirectCompPageRequest(Guid? PlayerId, DirectCompStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IDirectCompReader
{
    /// <summary>En yeniden eskiye imleçli liste: (RequestedAt, Id) çiftinden öncekiler; Take+1 satır döner.</summary>
    Task<IReadOnlyList<DirectComp>> List(TenantId tenantId, DirectCompPageRequest page, CancellationToken ct);
}

public interface ICompPolicyStore
{
    /// <summary>Tanımlı ayar yoksa güvenli varsayılan.</summary>
    Task<CompPolicy> Current(TenantId tenantId, CancellationToken ct);

    Task<CompPolicyProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(CompPolicyProposal proposal);

    /// <summary>Onaylanan ayarı geçerli yapar.</summary>
    void Apply(TenantId tenantId, CompPolicy policy);
}
