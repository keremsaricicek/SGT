using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class HotelDbContext
{
    internal DbSet<RoomCompGrantRow> RoomCompGrants => Set<RoomCompGrantRow>();

    internal DbSet<UnmatchedChargeRow> UnmatchedCharges => Set<UnmatchedChargeRow>();

    private static void ConfigureCasino(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RoomCompGrantRow>(e =>
        {
            e.ToTable("room_comp_grants");
            e.HasKey(x => new { x.TenantId, x.CompId });
            e.HasIndex(x => new { x.TenantId, x.PlayerId, x.Currency });
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.Amount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<UnmatchedChargeRow>(e =>
        {
            e.ToTable("unmatched_room_charges");
            e.HasKey(x => new { x.TenantId, x.PaymentId });
            e.HasIndex(x => new { x.TenantId, x.ReceivedAt, x.PaymentId });
            e.Property(x => x.RoomReference).HasMaxLength(50);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Reason).HasMaxLength(12);
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });
    }
}

internal sealed class RoomCompGrantRow
{
    public Guid TenantId { get; set; }

    public Guid CompId { get; set; }

    public Guid PlayerId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public DateTimeOffset GrantedAt { get; set; }
}

internal sealed class UnmatchedChargeRow
{
    public Guid TenantId { get; set; }

    public Guid PaymentId { get; set; }

    public Guid TabId { get; set; }

    public string RoomReference { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid? AssignedReservationId { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}
