using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

internal sealed class PlayerHistoryReader(PlayerDbContext db) : IPlayerHistoryReader
{
    public async Task<IReadOnlyList<PlayerHistoryEntry>> Page(
        TenantId tenantId, PlayerId playerId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.History.AsNoTracking()
            .Where(h => h.TenantId == tenantId.Value && h.PlayerId == playerId.Value && h.OccurredAt >= from && h.OccurredAt < to);
        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(h => h.OccurredAt < at || (h.OccurredAt == at && h.Id.CompareTo(id) < 0));
        }

        return await query
            .OrderByDescending(h => h.OccurredAt).ThenByDescending(h => h.Id)
            .Take(take)
            .Select(h => new PlayerHistoryEntry(h.Id, h.Kind, h.Detail, h.Actor, h.Terminal, h.ReasonCode, h.OccurredAt))
            .ToListAsync(ct);
    }
}
