using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Location;
using Sgt.Modules.CasinoPlayer.Domain;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Location;

/// <summary>Masa konumu: GamingFloor'un süren rating bilgisi (yalnızca Contracts üzerinden).</summary>
internal sealed class TablePlayerLocationSource(IPlayerLocationQuery floor) : IPlayerLocationSource
{
    public async Task<PlayerLocationView?> CurrentLocation(TenantId tenantId, PlayerId playerId, CancellationToken ct) =>
        await floor.CurrentLocation(tenantId, playerId.Value, ct) is { } at ? new PlayerLocationView(LocationKind.Table, at.TableCode, at.Since) : null;
}
