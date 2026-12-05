using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Tesis ayarında öneri, onay veya red oldu (Spec 019 KK4). Denetime düşer. Change: Proposed, Approved, Rejected.
/// Scope: Vault, PlayerAccount, Marker, Crypto, CompPayout. Document: önerilen JSON belge (tavan, eşik, kur sapması; kişisel veri yok).
/// ResultVersion yalnız Approved'de (yeni yürürlükteki sürüm).
/// </summary>
public sealed record FacilitySettingChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid ProposalId,
    string Scope,
    string Change,
    int BaseVersion,
    int? ResultVersion,
    string Document) : IAuditableEvent
{
    public string Summary => $"Tesis ayarı {Scope}: {Change}";
}
