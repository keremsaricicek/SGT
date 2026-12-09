using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

internal sealed class PlayerNameQuery(PlayerDbContext db) : IPlayerNameQuery
{
    public async Task<IReadOnlyDictionary<Guid, PlayerNameDto>> Names(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        if (playerIds.Count == 0)
        {
            return new Dictionary<Guid, PlayerNameDto>();
        }

        var ids = playerIds.Distinct().ToList();
        var rows = await db.Players.AsNoTracking().Where(p => p.TenantId == tenantId.Value && ids.Contains(p.Id)).Select(p => new { p.Id, p.Number, p.FirstName, p.LastName }).ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => new PlayerNameDto(r.Number, Short(r.FirstName, r.LastName)));
    }

    private static string Short(string first, string last) => string.IsNullOrWhiteSpace(last) ? first : $"{first} {last.Trim()[0]}.";
}
