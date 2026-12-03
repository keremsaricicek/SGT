using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

internal sealed class PlayerHistoryReader(PlayerDbContext db) : IPlayerHistoryReader
{
    public async Task<IReadOnlyList<PlayerHistoryEntry>> Between(
        TenantId tenantId, PlayerId playerId, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken ct) =>
        await db.History.AsNoTracking()
            .Where(h => h.TenantId == tenantId.Value && h.PlayerId == playerId.Value && h.OccurredAt >= from && h.OccurredAt < to)
            .OrderByDescending(h => h.OccurredAt)
            .Take(take)
            .Select(h => new PlayerHistoryEntry(h.Kind, h.Detail, h.Actor, h.Terminal, h.ReasonCode, h.OccurredAt))
            .ToListAsync(ct);
}
