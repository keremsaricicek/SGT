using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Profile;

public sealed class PlayerStatusQuery(IPlayerRepository players, IClock clock) : IPlayerStatusQuery
{
    public async Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var player = await players.Get(tenantId, new PlayerId(playerId), ct);
        if (player is null)
        {
            return null;
        }

        var now = clock.UtcNow;
        return new PlayerStatusDto(
            player.Id.Value,
            player.Number.Value,
            player.IsRestricted(now),
            player.HasWarning(now),
            player.Restrictions.Where(r => r.IsActiveAt(now)).Select(r => r.Type.ToString()).Distinct().ToList());
    }
}
