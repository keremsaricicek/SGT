using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

/// <summary>Rapor kaynağı (salt okuma): host atamaları ve oyuncu numaraları. Yalnız kimlik/numara seçilir; ad, belge, telefon okunmaz.</summary>
internal sealed class PlayerReportQuery(PlayerDbContext db) : IPlayerReportQuery
{
    public async Task<IReadOnlyList<HostAssignmentDto>> HostAssignments(TenantId tenantId, CancellationToken ct) =>
        await db.Players.AsNoTracking()
            .Where(p => p.TenantId == tenantId.Value && p.HostId != null)
            .Select(p => new HostAssignmentDto(p.HostId!.Value, p.Id))
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> PlayerNumbers(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        if (playerIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var ids = playerIds.Distinct().ToList();
        return await db.Players.AsNoTracking()
            .Where(p => p.TenantId == tenantId.Value && ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Number, ct);
    }
}
