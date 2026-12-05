using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class HotelDbContext
{
    internal DbSet<MaintenanceRow> Maintenance => Set<MaintenanceRow>();

    internal DbSet<ServiceResourceRow> ServiceResources => Set<ServiceResourceRow>();

    internal DbSet<ServiceBookingRow> ServiceBookings => Set<ServiceBookingRow>();

    private static void ConfigureOperations(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MaintenanceRow>(e =>
        {
            e.ToTable("maintenance_requests");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.RoomId }).HasFilter("room_id IS NOT NULL");
            e.HasOne<RoomRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoomId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.AreaLabel).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Priority).HasMaxLength(10);
            e.Property(x => x.Status).HasMaxLength(12);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<ServiceResourceRow>(e =>
        {
            e.ToTable("service_resources");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Kind).HasMaxLength(12);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.HourlyRate).HasPrecision(18, 2);
            e.Property(x => x.TaxRatePercent).HasPrecision(5, 2);
        });

        modelBuilder.Entity<ServiceBookingRow>(e =>
        {
            e.ToTable("service_bookings");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.ResourceId, x.StartAt });
            e.HasIndex(x => new { x.TenantId, x.StartAt, x.Id });
            e.HasOne<ServiceResourceRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.ResourceId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasMaxLength(12);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.TaxRatePercent).HasPrecision(5, 2);
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.Version).IsRowVersion();
        });
    }
}

internal sealed class MaintenanceRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid? RoomId { get; set; }

    public string? AreaLabel { get; set; }

    public string Description { get; set; } = string.Empty;

    public string Priority { get; set; } = string.Empty;

    public bool OutOfOrder { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class ServiceResourceRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal HourlyRate { get; set; }

    public decimal TaxRatePercent { get; set; }
}

internal sealed class ServiceBookingRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid ResourceId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public DateTimeOffset StartAt { get; set; }

    public DateTimeOffset EndAt { get; set; }

    public Guid? ReservationId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Price { get; set; }

    public decimal TaxRatePercent { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid CreatedBy { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}
