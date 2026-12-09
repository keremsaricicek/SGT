using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

/// <summary>Tesis giriş ayarı; değişiklik ve denetim olayı tek SaveChanges'te yazılır.</summary>
internal sealed class EntrySettingsStore(PlayerDbContext db, IntegrationEventSerializer serializer) : IEntrySettingsStore
{
    public async Task<int> MinimumAge(TenantId tenantId, CancellationToken ct) =>
        await db.EntrySettings.AsNoTracking().Where(s => s.TenantId == tenantId.Value).Select(s => (int?)s.MinimumAge).SingleOrDefaultAsync(ct)
        ?? EntryPolicy.DefaultMinimumAge;

    public async Task Change(TenantId tenantId, int minimumAge, EntrySettingsChangedV1 change, CancellationToken ct)
    {
        var row = await db.EntrySettings.SingleOrDefaultAsync(s => s.TenantId == tenantId.Value, ct);
        if (row is null)
        {
            db.EntrySettings.Add(new EntrySettingsRow { TenantId = tenantId.Value, MinimumAge = minimumAge, UpdatedAt = change.OccurredAt, UpdatedBy = change.Audit.Actor.Value });
        }
        else
        {
            row.MinimumAge = minimumAge;
            row.UpdatedAt = change.OccurredAt;
            row.UpdatedBy = change.Audit.Actor.Value;
        }

        db.Set<OutboxMessage>().Add(serializer.ToOutbox(change));
        await db.SaveChangesAsync(ct);
    }
}
