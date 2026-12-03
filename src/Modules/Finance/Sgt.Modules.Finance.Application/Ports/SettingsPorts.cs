using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IFacilitySettingRepository
{
    Task<FacilitySettingProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(FacilitySettingProposal proposal);
}

/// <summary>Tesis ayarı okuma modeli: filtre ve sayfalama SQL'de yapılır.</summary>
public interface IFacilitySettingQuery
{
    /// <summary>Kapsamın yürürlükteki sürümü; hiç ayar yoksa 0 (sabit varsayılan geçerli).</summary>
    Task<int> CurrentVersion(TenantId tenantId, FacilityPolicyScope scope, CancellationToken ct);

    /// <summary>Her kapsamın en son onaylı sürümü (yalnız ayarı olanlar).</summary>
    Task<IReadOnlyList<SettingVersionRecord>> Current(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<SettingProposalView>> ListProposals(TenantId tenantId, SettingProposalFilter filter, CancellationToken ct);
}

public sealed record SettingVersionRecord(FacilityPolicyScope Scope, int Version, string Document, DateTimeOffset ApprovedAt, Guid ApprovedBy);

public sealed record SettingProposalFilter(FacilityPolicyScope? Scope, DecisionStatus? Status, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

public sealed record SettingProposalView(
    Guid Id, string Scope, string Document, int BaseVersion, string Note, string Status, DateTimeOffset RequestedAt, Guid RequestedBy,
    Guid? DecidedBy, DateTimeOffset? DecidedAt, int? ResultVersion);
