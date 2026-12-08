using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Dealers;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence;

/// <summary>Dealer atamaları (Spec 079). Silinmez; yalnız ended_at bir kez yazılır (tetikleyici migration'da).</summary>
public sealed partial class FloorDbContext
{
    internal DbSet<DealerAssignmentRow> DealerAssignments => Set<DealerAssignmentRow>();

    private static void ConfigureDealers(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<DealerAssignmentRow>(e =>
        {
            e.ToTable("dealer_assignments", t =>
            {
                t.HasCheckConstraint("ck_dealer_assignments_code", "dealer_code ~ '^[A-Z0-9-]{1,20}$'");
                t.HasCheckConstraint("ck_dealer_assignments_period", "ended_at IS NULL OR ended_at >= started_at");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.TableId }).IsUnique().HasFilter("ended_at IS NULL").HasDatabaseName("ux_dealer_assignments_open_table");
            e.HasIndex(r => new { r.TenantId, r.DealerId }).IsUnique().HasFilter("ended_at IS NULL").HasDatabaseName("ux_dealer_assignments_open_dealer");
            e.HasIndex(r => new { r.TenantId, r.StartedAt });
            e.Property(r => r.TableCode).HasMaxLength(20);
            e.Property(r => r.DealerCode).HasMaxLength(20);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });
}

internal sealed class DealerAssignmentRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid TableId { get; set; }

    public string TableCode { get; set; } = string.Empty;

    public Guid DealerId { get; set; }

    public string DealerCode { get; set; } = string.Empty;

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class DealerAssignmentRepository(FloorDbContext db) : IDealerAssignmentRepository
{
    private readonly Dictionary<Guid, DealerAssignmentRow> _tracked = [];

    public Task<DealerAssignment?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Load(r => r.TenantId == tenantId.Value && r.Id == id, ct);

    public Task<DealerAssignment?> OpenForTable(TenantId tenantId, Guid tableId, CancellationToken ct) =>
        Load(r => r.TenantId == tenantId.Value && r.TableId == tableId && r.EndedAt == null, ct);

    public Task<DealerAssignment?> OpenForDealer(TenantId tenantId, Guid dealerId, CancellationToken ct) =>
        Load(r => r.TenantId == tenantId.Value && r.DealerId == dealerId && r.EndedAt == null, ct);

    public async Task<IReadOnlyList<DealerAssignment>> List(TenantId tenantId, Guid? tableId, bool openOnly, DateTimeOffset? from, DateTimeOffset? to, int take, CancellationToken ct)
    {
        var q = db.DealerAssignments.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (tableId is { } t)
        {
            q = q.Where(r => r.TableId == t);
        }

        if (openOnly)
        {
            q = q.Where(r => r.EndedAt == null);
        }

        if (from is { } f)
        {
            q = q.Where(r => r.StartedAt >= f);
        }

        if (to is { } u)
        {
            q = q.Where(r => r.StartedAt < u);
        }

        return (await q.OrderByDescending(r => r.StartedAt).ThenBy(r => r.Id).Take(take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    public void Add(DealerAssignment a)
    {
        var row = new DealerAssignmentRow
        {
            TenantId = a.TenantId.Value, Id = a.Id, TableId = a.TableId, TableCode = a.TableCode, DealerId = a.DealerId, DealerCode = a.DealerCode, StartedAt = a.StartedAt,
            EndedAt = a.EndedAt, ActorId = a.Audit.Actor.Value, Terminal = a.Audit.Terminal, ReasonCode = a.Audit.Reason.Value, CorrelationId = a.Audit.CorrelationId,
        };
        db.DealerAssignments.Add(row);
        _tracked[a.Id] = row;
    }

    public void Update(DealerAssignment assignment)
    {
        if (_tracked.TryGetValue(assignment.Id, out var row))
        {
            row.EndedAt = assignment.EndedAt;
        }
    }

    private async Task<DealerAssignment?> Load(System.Linq.Expressions.Expression<Func<DealerAssignmentRow, bool>> filter, CancellationToken ct)
    {
        var row = await db.DealerAssignments.SingleOrDefaultAsync(filter, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    private static DealerAssignment ToDomain(DealerAssignmentRow r) => DealerAssignment.Restore(
        r.Id, new TenantId(r.TenantId), r.TableId, r.TableCode, r.DealerId, r.DealerCode, r.StartedAt, r.EndedAt,
        new AuditContext(new UserId(r.ActorId), r.Terminal, ReasonCode.Of(r.ReasonCode), r.CorrelationId));
}
