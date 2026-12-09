using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

/// <summary>Fiyat planı (Spec 059), gece denetimi (060), fatura/makbuz (061), cari hesap (062) tabloları.</summary>
internal sealed partial class HotelDbContext
{
    internal DbSet<RatePlanRow> RatePlans => Set<RatePlanRow>();

    internal DbSet<ReservationNightRow> ReservationNights => Set<ReservationNightRow>();

    internal DbSet<NightAuditRow> NightAudits => Set<NightAuditRow>();

    internal DbSet<NightAuditSettingsRow> NightAuditSettings => Set<NightAuditSettingsRow>();

    internal DbSet<InvoiceRow> Invoices => Set<InvoiceRow>();

    internal DbSet<CityLedgerAccountRow> CityLedgerAccounts => Set<CityLedgerAccountRow>();

    internal DbSet<CityLedgerEntryRow> CityLedgerEntries => Set<CityLedgerEntryRow>();

    private static void ConfigureBilling(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RatePlanRow>(e =>
        {
            e.ToTable("rate_plans");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.RoomTypeId });
            e.HasOne<RoomTypeRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoomTypeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.BaseRate).HasPrecision(18, 2);
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Seasons).WithOne().HasForeignKey(x => new { x.TenantId, x.RatePlanId });
        });

        modelBuilder.Entity<RateSeasonRow>(e =>
        {
            e.ToTable("rate_seasons");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.Rate).HasPrecision(18, 2);
        });

        modelBuilder.Entity<ReservationNightRow>(e =>
        {
            e.ToTable("reservation_nights");
            e.HasKey(x => new { x.TenantId, x.ReservationId, x.Night });
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasOne<ReservationRow>().WithMany(r => r.Nights).HasForeignKey(x => new { x.TenantId, x.ReservationId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<NightAuditRow>(e =>
        {
            e.ToTable("night_audits");
            e.HasKey(x => new { x.TenantId, x.BusinessDate });
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<NightAuditSettingsRow>(e =>
        {
            e.ToTable("night_audit_settings");
            e.HasKey(x => x.TenantId);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<InvoiceRow>(e =>
        {
            e.ToTable("invoices");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Series, x.Sequence }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.FolioId }).IsUnique().HasFilter("kind = 'Invoice'").HasDatabaseName("ux_invoices_one_per_folio");
            e.HasIndex(x => new { x.TenantId, x.PaymentEntryId }).IsUnique().HasFilter("payment_entry_id IS NOT NULL").HasDatabaseName("ux_invoices_one_per_payment");
            e.HasIndex(x => new { x.TenantId, x.IssuedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.FolioId, x.IssuedAt });
            e.HasOne<FolioRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.FolioId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasMaxLength(10);
            e.Property(x => x.Series).HasMaxLength(12);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.BillToName).HasMaxLength(200);
            e.Property(x => x.BillToTaxNo).HasMaxLength(30);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.TenantId, x.InvoiceId });
        });

        modelBuilder.Entity<InvoiceLineRow>(e =>
        {
            e.ToTable("invoice_lines");
            e.HasKey(x => new { x.TenantId, x.InvoiceId, x.No });
            e.Property(x => x.Kind).HasMaxLength(14);
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.Gross).HasPrecision(18, 2);
            e.Property(x => x.Tax).HasPrecision(18, 2);
            e.Property(x => x.TaxRatePercent).HasPrecision(5, 2);
        });

        modelBuilder.Entity<InvoiceCounterRow>(e =>
        {
            e.ToTable("invoice_counters");
            e.HasKey(x => new { x.TenantId, x.Series });
            e.Property(x => x.Series).HasMaxLength(12);
        });

        modelBuilder.Entity<CityLedgerAccountRow>(e =>
        {
            e.ToTable("city_ledger_accounts");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Currency).HasColumnType("char(3)");
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => new { x.TenantId, x.AccountId });
        });

        modelBuilder.Entity<CityLedgerEntryRow>(e =>
        {
            e.ToTable("city_ledger_entries");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.AccountId, x.At });
            e.HasIndex(x => new { x.TenantId, x.FolioId }).HasFilter("folio_id IS NOT NULL");
            e.Property(x => x.Direction).HasMaxLength(6);
            e.Property(x => x.Kind).HasMaxLength(14);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Method).HasMaxLength(14);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class RatePlanRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid RoomTypeId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal BaseRate { get; set; }

    public int MinNights { get; set; }

    public bool Active { get; set; } = true;

    public int Touch { get; set; }

    public uint Version { get; set; }

    public List<RateSeasonRow> Seasons { get; set; } = [];
}

internal sealed class RateSeasonRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid RatePlanId { get; set; }

    public DateOnly From { get; set; }

    public DateOnly To { get; set; }

    public decimal Rate { get; set; }

    public int MinNights { get; set; }

    public bool ClosedToArrival { get; set; }

    public bool ClosedToDeparture { get; set; }
}

internal sealed class ReservationNightRow
{
    public Guid TenantId { get; set; }

    public Guid ReservationId { get; set; }

    public DateOnly Night { get; set; }

    public decimal Amount { get; set; }
}

internal sealed class NightAuditRow
{
    public Guid TenantId { get; set; }

    public DateOnly BusinessDate { get; set; }

    public Guid Id { get; set; }

    public int StaysProcessed { get; set; }

    public int NightsPosted { get; set; }

    public int NoShows { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class InvoiceRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Series { get; set; } = string.Empty;

    public long Sequence { get; set; }

    public Guid FolioId { get; set; }

    public Guid ReservationId { get; set; }

    public Guid? PaymentEntryId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string BillToName { get; set; } = string.Empty;

    public string? BillToTaxNo { get; set; }

    public DateOnly BusinessDate { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public List<InvoiceLineRow> Lines { get; set; } = [];
}

internal sealed class InvoiceLineRow
{
    public Guid TenantId { get; set; }

    public Guid InvoiceId { get; set; }

    public int No { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal Gross { get; set; }

    public decimal TaxRatePercent { get; set; }

    public decimal Tax { get; set; }
}

internal sealed class InvoiceCounterRow
{
    public Guid TenantId { get; set; }

    public string Series { get; set; } = string.Empty;

    public long LastNumber { get; set; }
}

internal sealed class CityLedgerAccountRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public int Touch { get; set; }

    public uint Version { get; set; }

    public List<CityLedgerEntryRow> Entries { get; set; } = [];
}

internal sealed class CityLedgerEntryRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public string Direction { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public Guid? FolioId { get; set; }

    public string? Method { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}
