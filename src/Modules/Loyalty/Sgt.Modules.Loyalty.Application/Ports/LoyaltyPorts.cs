using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Rules;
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

public sealed record AdjustmentPageRequest(DecisionStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record AdjustmentRow(
    Guid Id, Guid PlayerId, long Points, string Text, string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

public sealed record ProposalPageRequest(DecisionStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

/// <summary>Kural ve comp politikası önerileri (salt okunur); en yeniden eskiye imleçli, filtre SQL'de, Take+1 satır döner.</summary>
public interface IProposalReader
{
    Task<IReadOnlyList<RuleProposalView>> ListRules(TenantId tenantId, ProposalPageRequest page, CancellationToken ct);

    Task<IReadOnlyList<CompPolicyProposalView>> ListCompPolicies(TenantId tenantId, ProposalPageRequest page, CancellationToken ct);
}

public interface IAdjustmentReader
{
    /// <summary>En yeniden eskiye imleçli liste: (RequestedAt, Id) çiftinden öncekiler; filtre SQL'de, Take+1 satır döner.</summary>
    Task<IReadOnlyList<AdjustmentRow>> List(TenantId tenantId, AdjustmentPageRequest page, CancellationToken ct);
}

public interface ILoyaltyRuleStore
{
    /// <summary>Son sürüm; onaylı kural seti yoksa varsayılan (Version 0).</summary>
    Task<LoyaltyRules> Current(TenantId tenantId, CancellationToken ct);

    /// <summary>Belirli kural sürümü (0 = varsayılan); yoksa null. Rating düzeltmesi kazanıldığı sürümle hesaplanır.</summary>
    Task<LoyaltyRules?> Get(TenantId tenantId, int version, CancellationToken ct);

    Task<LoyaltyRulesProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(LoyaltyRulesProposal proposal);

    /// <summary>Onaylanan seti yeni sürüm olarak ekler (silinmez/değişmez).</summary>
    void Publish(TenantId tenantId, LoyaltyRules rules, int version, Guid proposalId, UserId approvedBy, DateTimeOffset at);
}

public interface IExpiryCandidates
{
    /// <summary>
    /// Kesitten önce puan kazanmış ve bu çalıştırmada (runId) henüz süre dolumu kaydı olmayan oyuncular; oyuncu kimliğine göre
    /// sıralı imleç, filtre SQL'de.
    /// </summary>
    Task<IReadOnlyList<Guid>> PlayersDue(TenantId tenantId, DateTimeOffset cutoff, Guid runId, Guid? afterPlayerId, int take, CancellationToken ct);
}

public interface ILoyaltyInbox : IInbox
{
}

public interface ILoyaltyUnitOfWork : IUnitOfWork
{
    /// <summary>Toplu işte parti sonrası izlenen nesneleri bırakır (bellek sabit kalsın).</summary>
    void Release();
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
