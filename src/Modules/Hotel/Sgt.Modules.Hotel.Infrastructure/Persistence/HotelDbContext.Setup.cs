using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class HotelDbContext
{
    internal DbSet<RoomTypeRow> RoomTypes => Set<RoomTypeRow>();

    internal DbSet<RoomRow> Rooms => Set<RoomRow>();

    internal DbSet<GuestRow> Guests => Set<GuestRow>();

    internal DbSet<GuestAnonymizationRow> GuestAnonymizations => Set<GuestAnonymizationRow>();

    internal DbSet<ReservationRow> Reservations => Set<ReservationRow>();

    private static void ConfigureSetup(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RoomTypeRow>(e =>
        {
            e.ToTable("room_types");
            e.HasKey(t => new { t.TenantId, t.Id });
            e.HasIndex(t => new { t.TenantId, t.Code }).IsUnique();
            e.Property(t => t.Code).HasMaxLength(20);
            e.Property(t => t.Name).HasMaxLength(100);
            e.Property(t => t.Currency).HasColumnType("char(3)");
            e.Property(t => t.NightlyRate).HasPrecision(18, 2);
            e.Property(t => t.TaxRatePercent).HasPrecision(5, 2);
            e.Property(t => t.Version).IsRowVersion();
        });

        modelBuilder.Entity<RoomRow>(e =>
        {
            e.ToTable("rooms");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Number }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.RoomTypeId });
            e.HasOne<RoomTypeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RoomTypeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Number).HasMaxLength(10);
            e.Property(r => r.Status).HasMaxLength(12);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<GuestRow>(e =>
        {
            e.ToTable("guests", t => t.HasCheckConstraint("ck_guests_vip_level", "vip_level IN ('None','Vip','Vvip')"));
            e.HasKey(g => new { g.TenantId, g.Id });
            e.HasIndex(g => new { g.TenantId, g.DocumentIndex }).IsUnique();
            e.HasIndex(g => new { g.TenantId, g.PlayerId }).IsUnique().HasFilter("player_id IS NOT NULL").HasDatabaseName("ux_guests_player");
            e.HasIndex(g => new { g.TenantId, g.LastName });
            e.Property(g => g.FirstName).HasMaxLength(100);
            e.Property(g => g.LastName).HasMaxLength(100);
            e.Property(g => g.Nationality).HasColumnType("char(2)");
            e.Property(g => g.DocumentType).HasMaxLength(20);
            e.Property(g => g.DocumentIndex).HasMaxLength(100);
            e.Property(g => g.VipLevel).HasMaxLength(10).HasDefaultValue("None");
            e.Property(g => g.Version).IsRowVersion();
        });

        modelBuilder.Entity<GuestAnonymizationRow>(e =>
        {
            e.ToTable("guest_anonymizations");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.GuestId });
            e.HasIndex(x => new { x.TenantId, x.GuestId }).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_guest_anonymizations_one_pending");
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.RequestTerminal).HasMaxLength(100);
            e.Property(x => x.RequestReasonCode).HasMaxLength(50);
            e.Property(x => x.DecisionTerminal).HasMaxLength(100);
            e.Property(x => x.DecisionReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<ReservationRow>(e =>
        {
            e.ToTable("reservations");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.CreatedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RoomTypeId, r.Status, r.Arrival });
            e.HasIndex(r => new { r.TenantId, r.RoomId }).IsUnique().HasFilter("status = 'CheckedIn'").HasDatabaseName("ux_reservations_one_checked_in_per_room");
            e.HasOne<RoomTypeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RoomTypeId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<RoomRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.RoomId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<GuestRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.GuestId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Currency).HasColumnType("char(3)");
            e.Property(r => r.NightlyRate).HasPrecision(18, 2);
            e.Property(r => r.TaxRatePercent).HasPrecision(5, 2);
            e.Property(r => r.TotalAmount).HasPrecision(18, 2);
            e.Property(r => r.Source).HasMaxLength(12);
            e.Property(r => r.Status).HasMaxLength(12);
            e.Property(r => r.DecisionStatus).HasMaxLength(10);
            e.Property(r => r.CreateTerminal).HasMaxLength(100);
            e.Property(r => r.CreateReasonCode).HasMaxLength(50);
            e.Property(r => r.DecisionTerminal).HasMaxLength(100);
            e.Property(r => r.DecisionReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });
    }
}

internal sealed class RoomTypeRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int MaxOccupancy { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal NightlyRate { get; set; }

    public decimal TaxRatePercent { get; set; }

    public bool Active { get; set; } = true;

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class RoomRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Number { get; set; } = string.Empty;

    public int Floor { get; set; }

    public Guid RoomTypeId { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? StatusBy { get; set; }

    public bool Active { get; set; } = true;

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class GuestRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Nationality { get; set; } = string.Empty;

    public DateOnly? BirthDate { get; set; }

    public string DocumentType { get; set; } = string.Empty;

    /// <summary>Şifreli belge numarası (AES-GCM).</summary>
    public string DocumentCipher { get; set; } = string.Empty;

    /// <summary>Kör indeks (HMAC): tür + numara.</summary>
    public string DocumentIndex { get; set; } = string.Empty;

    public string? PhoneCipher { get; set; }

    public string VipLevel { get; set; } = "None";

    /// <summary>Şifreli tercihler (AES-GCM, serbest metin).</summary>
    public string? PreferencesCipher { get; set; }

    /// <summary>Şifreli resepsiyon notları (AES-GCM, serbest metin).</summary>
    public string? NotesCipher { get; set; }

    public Guid? PlayerId { get; set; }

    public DateTimeOffset? AnonymizedAt { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class ReservationRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid RoomTypeId { get; set; }

    public DateOnly Arrival { get; set; }

    public DateOnly Departure { get; set; }

    public int Adults { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal NightlyRate { get; set; }

    public decimal TaxRatePercent { get; set; }

    public Guid? RatePlanId { get; set; }

    public decimal TotalAmount { get; set; }

    public List<ReservationNightRow> Nights { get; set; } = [];

    public string Source { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string CreateTerminal { get; set; } = string.Empty;

    public string CreateReasonCode { get; set; } = string.Empty;

    public Guid CreateCorrelationId { get; set; }

    public Guid? GuestId { get; set; }

    public Guid? PlayerId { get; set; }

    public Guid? RoomId { get; set; }

    public string? DecisionStatus { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public DateTimeOffset? CheckedInAt { get; set; }

    public DateTimeOffset? CheckedOutAt { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class GuestAnonymizationRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid GuestId { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }
}
