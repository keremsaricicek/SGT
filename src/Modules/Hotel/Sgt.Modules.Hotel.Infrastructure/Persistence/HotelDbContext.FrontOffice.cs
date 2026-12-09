using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class HotelDbContext
{
    internal DbSet<GuaranteeRow> Guarantees => Set<GuaranteeRow>();

    internal DbSet<ReservationLinkRow> ReservationLinks => Set<ReservationLinkRow>();

    internal DbSet<RoomKeyRow> RoomKeys => Set<RoomKeyRow>();

    internal DbSet<GroupBlockRow> GroupBlocks => Set<GroupBlockRow>();

    internal DbSet<StayPackageRow> StayPackages => Set<StayPackageRow>();

    internal DbSet<HousekeepingTaskRow> HousekeepingTasks => Set<HousekeepingTaskRow>();

    private static void ConfigureFrontOffice(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GuaranteeRow>(e =>
        {
            e.ToTable("reservation_guarantees");
            e.HasKey(x => new { x.TenantId, x.ReservationId });
            e.HasOne<ReservationRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReservationId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasMaxLength(10);
            e.Property(x => x.DepositAmount).HasPrecision(18, 2);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<ReservationLinkRow>(e =>
        {
            e.ToTable("reservation_links");
            e.HasKey(x => new { x.TenantId, x.ReservationId, x.Kind });
            e.HasIndex(x => new { x.TenantId, x.Kind, x.RelatedId });
            e.HasOne<ReservationRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReservationId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasMaxLength(12);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<RoomKeyRow>(e =>
        {
            e.ToTable("room_keys");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.ReservationId, x.Status });
            e.HasOne<ReservationRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReservationId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<RoomRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoomId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.VendorRef).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<GroupBlockRow>(e =>
        {
            e.ToTable("group_blocks");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.TenantId, x.BlockId });
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<GroupBlockLineRow>(e =>
        {
            e.ToTable("group_block_lines");
            e.HasKey(x => new { x.TenantId, x.BlockId, x.RoomTypeId });
            e.HasOne<RoomTypeRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoomTypeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.NightlyRate).HasPrecision(18, 2);
        });

        modelBuilder.Entity<StayPackageRow>(e =>
        {
            e.ToTable("stay_packages");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasOne<RoomTypeRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoomTypeId }).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Components).WithOne().HasForeignKey(x => new { x.TenantId, x.PackageId });
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.RoomAmount).HasPrecision(18, 2);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<PackageComponentRow>(e =>
        {
            e.ToTable("stay_package_components");
            e.HasKey(x => new { x.TenantId, x.PackageId, x.Position });
            e.Property(x => x.Kind).HasMaxLength(14);
            e.Property(x => x.Description).HasMaxLength(100);
            e.Property(x => x.AmountPerNight).HasPrecision(18, 2);
            e.Property(x => x.TaxRatePercent).HasPrecision(5, 2);
        });

        modelBuilder.Entity<HousekeepingTaskRow>(e =>
        {
            e.ToTable("housekeeping_tasks");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.RoomId, x.Status });
            e.HasIndex(x => new { x.TenantId, x.AssignedTo, x.Status });
            e.HasOne<RoomRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoomId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasMaxLength(12);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(12);
            e.Property(x => x.Version).IsRowVersion();
        });
    }
}

internal sealed class GuaranteeRow
{
    public Guid TenantId { get; set; }

    public Guid ReservationId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public decimal DepositAmount { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class ReservationLinkRow
{
    public Guid TenantId { get; set; }

    public Guid ReservationId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid RelatedId { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class RoomKeyRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid ReservationId { get; set; }

    public Guid RoomId { get; set; }

    public DateTimeOffset ValidFrom { get; set; }

    public DateTimeOffset ValidTo { get; set; }

    public string VendorRef { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid IssuedBy { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class GroupBlockRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public DateOnly Arrival { get; set; }

    public DateOnly Departure { get; set; }

    public DateOnly CutOffDate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<GroupBlockLineRow> Lines { get; set; } = [];

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class GroupBlockLineRow
{
    public Guid TenantId { get; set; }

    public Guid BlockId { get; set; }

    public Guid RoomTypeId { get; set; }

    public int Rooms { get; set; }

    public decimal NightlyRate { get; set; }
}

internal sealed class StayPackageRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public Guid RoomTypeId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal RoomAmount { get; set; }

    public bool Active { get; set; } = true;

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<PackageComponentRow> Components { get; set; } = [];

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class PackageComponentRow
{
    public Guid TenantId { get; set; }

    public Guid PackageId { get; set; }

    public int Position { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public decimal AmountPerNight { get; set; }

    public decimal TaxRatePercent { get; set; }
}

internal sealed class HousekeepingTaskRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid RoomId { get; set; }

    public Guid AssignedTo { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string? Note { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}
