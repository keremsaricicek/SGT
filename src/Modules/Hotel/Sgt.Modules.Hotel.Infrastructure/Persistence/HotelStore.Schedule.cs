using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public List<(TenantId Tenant, HotelChange Change)> ScheduleChanges { get; } = [];
}

internal sealed partial class HotelUnitOfWork
{
    private void SyncSchedule()
    {
        foreach (var (tenant, change) in tracked.ScheduleChanges.ToList())
        {
            PublishChanges(tenant, "NightAuditSchedule", tenant.Value, [change]);
        }

        tracked.ScheduleChanges.Clear();
    }
}

internal sealed class NightAuditScheduleRepository(HotelDbContext db, TrackedHotel tracked) : INightAuditScheduleRepository
{
    public async Task<NightAuditSchedule?> Get(TenantId tenantId, CancellationToken ct)
    {
        var row = await db.NightAuditSettings.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value, ct);
        return row is null ? null : new NightAuditSchedule(tenantId, row.Enabled, row.RunAt);
    }

    public async Task Save(NightAuditSchedule schedule, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        var row = await db.NightAuditSettings.SingleOrDefaultAsync(r => r.TenantId == schedule.TenantId.Value, ct);
        if (row is null)
        {
            row = new NightAuditSettingsRow { TenantId = schedule.TenantId.Value };
            db.NightAuditSettings.Add(row);
        }

        row.Enabled = schedule.Enabled;
        row.RunAt = schedule.RunAt;
        row.UpdatedBy = audit.Actor.Value;
        row.UpdatedAt = at;
        row.Terminal = audit.Terminal;
        row.ReasonCode = audit.Reason.Value;
        row.CorrelationId = audit.CorrelationId;
        row.Touch++;
        tracked.ScheduleChanges.Add((schedule.TenantId, HotelChange.Of("Configured", $"enabled={schedule.Enabled} runAt={schedule.RunAt:HH\\:mm}", audit, at)));
    }

    public async Task<IReadOnlyList<NightAuditSchedule>> Enabled(CancellationToken ct) =>
        (await db.NightAuditSettings.AsNoTracking().Where(r => r.Enabled).OrderBy(r => r.TenantId).ToListAsync(ct))
        .Select(r => new NightAuditSchedule(new TenantId(r.TenantId), true, r.RunAt)).ToList();
}

internal sealed class NightAuditSettingsRow
{
    public Guid TenantId { get; set; }

    public bool Enabled { get; set; }

    public TimeOnly RunAt { get; set; }

    public Guid UpdatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}
