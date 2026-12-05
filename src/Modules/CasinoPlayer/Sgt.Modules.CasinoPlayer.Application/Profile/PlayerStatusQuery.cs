using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Contracts;

namespace Sgt.Modules.CasinoPlayer.Application.Profile;

/// <summary>Durum sorgusu hafif okumayla çalışır (belge/şifreli alan çözümü yok); birçok oyuncu tek sorguyla okunur.</summary>
public sealed class PlayerStatusQuery(IPlayerRepository players, IClock clock) : IPlayerStatusQuery
{
    public async Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        (await GetStatuses(tenantId, [playerId], ct)).GetValueOrDefault(playerId);

    public async Task<IReadOnlyDictionary<Guid, PlayerStatusDto>> GetStatuses(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        if (playerIds.Count == 0)
        {
            return new Dictionary<Guid, PlayerStatusDto>();
        }

        var now = clock.UtcNow;
        return (await players.GetLight(tenantId, playerIds.Distinct().ToList(), ct)).ToDictionary(
            p => p.Id,
            p => new PlayerStatusDto(
                p.Id, p.Number, p.IsRestricted(now), p.HasWarning(now),
                p.Restrictions.Where(r => r.IsActiveAt(now)).Select(r => r.Type.ToString()).Distinct().ToList()));
    }
}
