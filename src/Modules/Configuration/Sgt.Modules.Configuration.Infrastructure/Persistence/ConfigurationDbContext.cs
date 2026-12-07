using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Configuration.Infrastructure.Persistence;

/// <summary>Configuration modülünün şeması. exchange_rates ve tenant_markers append-only'dir (Spec 004 KK3, Spec 012).</summary>
public sealed class ConfigurationDbContext(DbContextOptions<ConfigurationDbContext> options) : DbContext(options)
{
    public const string Schema = "configuration";

    internal DbSet<ExchangeRateRow> ExchangeRates => Set<ExchangeRateRow>();

    internal DbSet<TenantMarkerRow> TenantMarkers => Set<TenantMarkerRow>();

    internal DbSet<CodeListEntryRow> CodeListEntries => Set<CodeListEntryRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<ExchangeRateRow>(e =>
        {
            e.ToTable("exchange_rates");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.Currency, x.EffectiveFrom });
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Buy).HasPrecision(18, 6);
            e.Property(x => x.Sell).HasPrecision(18, 6);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<CodeListEntryRow>(e =>
        {
            e.ToTable("code_list_entries", t =>
            {
                t.HasCheckConstraint("ck_code_list_entries_list", "list_kind IN ('REASON_CODE','PAYMENT_METHOD','DOCUMENT_TYPE','VOID_REASON','INCIDENT_TYPE')");
                t.HasCheckConstraint("ck_code_list_entries_code", "code ~ '^[A-Z0-9_]{2,50}$'");
                t.HasCheckConstraint("ck_code_list_entries_names", "length(btrim(name_tr)) BETWEEN 1 AND 100 AND length(btrim(name_en)) BETWEEN 1 AND 100 AND sort_order BETWEEN 0 AND 10000");
            });
            e.HasKey(x => new { x.TenantId, x.ListKind, x.Code });
            e.Property(x => x.ListKind).HasMaxLength(30);
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.NameTr).HasMaxLength(100);
            e.Property(x => x.NameEn).HasMaxLength(100);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<TenantMarkerRow>(e =>
        {
            e.ToTable("tenant_markers");
            e.HasKey(x => new { x.TenantId, x.Code });
            e.Property(x => x.Code).HasMaxLength(50);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class TenantMarkerRow
{
    public Guid TenantId { get; set; }

    public string Code { get; set; } = string.Empty;

    public DateTimeOffset SetAt { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class ExchangeRateRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal Buy { get; set; }

    public decimal Sell { get; set; }

    public DateTimeOffset EffectiveFrom { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }
}

internal sealed class CodeListEntryRow
{
    public Guid TenantId { get; set; }

    public string ListKind { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string NameTr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public uint Version { get; set; }
}
