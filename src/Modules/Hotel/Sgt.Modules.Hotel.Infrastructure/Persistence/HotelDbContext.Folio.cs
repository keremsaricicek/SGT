using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class HotelDbContext
{
    internal DbSet<FolioRow> Folios => Set<FolioRow>();

    internal DbSet<FolioEntryRow> FolioEntries => Set<FolioEntryRow>();

    internal DbSet<TaxRateProposalRow> TaxRateProposals => Set<TaxRateProposalRow>();

    private static void ConfigureFolio(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FolioRow>(e =>
        {
            e.ToTable("folios");
            e.HasKey(f => new { f.TenantId, f.Id });
            e.HasOne<ReservationRow>().WithMany().HasForeignKey(f => new { f.TenantId, f.ReservationId }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(f => new { f.TenantId, f.ReservationId, f.Window }).IsUnique().HasDatabaseName("ux_folios_reservation_window");
            e.Property(f => f.Label).HasMaxLength(50);
            e.Property(f => f.Currency).HasColumnType("char(3)");
            e.Property(f => f.Status).HasMaxLength(10);
            e.Property(f => f.DebitTotal).HasPrecision(18, 2);
            e.Property(f => f.CreditTotal).HasPrecision(18, 2);
            e.Property(f => f.Version).IsRowVersion();
            e.HasMany(f => f.Entries).WithOne().HasForeignKey(x => new { x.TenantId, x.FolioId });
            e.HasMany(f => f.Reversals).WithOne().HasForeignKey(x => new { x.TenantId, x.FolioId });
        });

        modelBuilder.Entity<FolioEntryRow>(e =>
        {
            e.ToTable("folio_entries");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.FolioId, x.At });
            e.HasIndex(x => new { x.TenantId, x.ReversesEntryId }).IsUnique().HasFilter("reverses_entry_id IS NOT NULL").HasDatabaseName("ux_folio_entries_one_reversal");
            e.HasIndex(x => new { x.TenantId, x.FolioId, x.NightDate }).IsUnique().HasFilter("night_date IS NOT NULL").HasDatabaseName("ux_folio_entries_night_once");
            e.HasIndex(x => new { x.TenantId, x.SourceId }).IsUnique().HasFilter("source_id IS NOT NULL").HasDatabaseName("ux_folio_entries_source_once");
            e.HasIndex(x => new { x.TenantId, x.PlayerId }).HasFilter("player_id IS NOT NULL");
            e.HasIndex(x => new { x.TenantId, x.TransferredFromEntryId }).IsUnique().HasFilter("transferred_from_entry_id IS NOT NULL").HasDatabaseName("ux_folio_entries_transfer_once");
            e.Property(x => x.Kind).HasMaxLength(14);
            e.Property(x => x.Direction).HasMaxLength(6);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.TaxRatePercent).HasPrecision(5, 2);
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.OriginalCurrency).HasColumnType("char(3)");
            e.Property(x => x.OriginalAmount).HasPrecision(18, 2);
            e.Property(x => x.Rate).HasPrecision(18, 8);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<FolioReversalRow>(e =>
        {
            e.ToTable("folio_reversals");
            e.HasKey(x => new { x.TenantId, x.Id });
            // Aynı kalem için en çok bir BEKLEYEN düzeltme talebi (çift talep/çift ters kayıt yarışını veritabanı önler); kalem silinemez (kayıtlar append-only).
            e.HasIndex(x => new { x.TenantId, x.EntryId }).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_folio_reversals_one_pending");
            e.HasOne<FolioEntryRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.EntryId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.RequestTerminal).HasMaxLength(100);
            e.Property(x => x.RequestReasonCode).HasMaxLength(50);
            e.Property(x => x.DecisionTerminal).HasMaxLength(100);
            e.Property(x => x.DecisionReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<TaxRateProposalRow>(e =>
        {
            e.ToTable("tax_rate_proposals");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.DecidedAt });
            e.Property(x => x.RatePercent).HasPrecision(5, 2);
            e.Property(x => x.Status).HasMaxLength(10);
            e.Property(x => x.ProposeTerminal).HasMaxLength(100);
            e.Property(x => x.ProposeReasonCode).HasMaxLength(50);
            e.Property(x => x.DecisionTerminal).HasMaxLength(100);
            e.Property(x => x.DecisionReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class FolioRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid ReservationId { get; set; }

    public int Window { get; set; } = 1;

    public string? Label { get; set; }

    public Guid OpenedBy { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    /// <summary>Satır toplamlarının önbelleği; DB tetikleyicisi satırlarla eşitliği işlem sonunda doğrular.</summary>
    public decimal DebitTotal { get; set; }

    public decimal CreditTotal { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }

    public List<FolioEntryRow> Entries { get; set; } = [];

    public List<FolioReversalRow> Reversals { get; set; } = [];
}

internal sealed class FolioEntryRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid FolioId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Direction { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public decimal TaxRatePercent { get; set; }

    public string Description { get; set; } = string.Empty;

    public DateOnly? NightDate { get; set; }

    public Guid? SourceId { get; set; }

    public Guid? ReversesEntryId { get; set; }

    public bool IsDeposit { get; set; }

    public string? OriginalCurrency { get; set; }

    public decimal? OriginalAmount { get; set; }

    public decimal? Rate { get; set; }

    public Guid? PlayerId { get; set; }

    /// <summary>Aktarımla gelen kalemde kaynak kalem (tek seferlik; Spec 062).</summary>
    public Guid? TransferredFromEntryId { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class FolioReversalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid FolioId { get; set; }

    public Guid EntryId { get; set; }

    public string Note { get; set; } = string.Empty;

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

internal sealed class TaxRateProposalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public decimal RatePercent { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid ProposedBy { get; set; }

    public DateTimeOffset ProposedAt { get; set; }

    public string ProposeTerminal { get; set; } = string.Empty;

    public string ProposeReasonCode { get; set; } = string.Empty;

    public Guid ProposeCorrelationId { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }
}
