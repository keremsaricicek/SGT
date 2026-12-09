using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Contracts;

/// <summary>Host ataması: oyuncunun host'u (kişisel veri yok).</summary>
public sealed record HostAssignmentDto(Guid HostUserId, Guid PlayerId);

/// <summary>Rapor kaynağı (salt okuma): host atamaları ve oyuncu numaraları. Ad/kimlik/belge döndürülmez.</summary>
public interface IPlayerReportQuery
{
    Task<IReadOnlyList<HostAssignmentDto>> HostAssignments(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, string>> PlayerNumbers(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct);
}
