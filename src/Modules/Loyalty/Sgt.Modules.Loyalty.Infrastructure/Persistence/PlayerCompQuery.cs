using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence;

/// <summary>Oyuncunun etkin Food comp toplamı (Spec 033); filtre ve toplama SQL'de.</summary>
internal sealed class PlayerCompQuery(LoyaltyDbContext db) : IPlayerCompQuery
{
    public async Task<IReadOnlyList<PlayerCompTotal>> EffectiveFoodComp(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var food = nameof(CompKind.Food);
        var granted = nameof(DirectCompStatus.Granted);
        var approved = nameof(DirectCompStatus.Approved);
        return await db.DirectComps.AsNoTracking()
            .Where(c => c.TenantId == tenantId.Value && c.PlayerId == playerId && c.Kind == food && (c.Status == granted || c.Status == approved))
            .GroupBy(c => c.Currency)
            .Select(g => new PlayerCompTotal(g.Key, g.Sum(x => x.Amount)))
            .ToListAsync(ct);
    }
}
