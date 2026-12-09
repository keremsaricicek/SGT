using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Reporting.Infrastructure.Persistence;

/// <summary>Reporting şeması: yalnız hedef/bütçe önerileri (Spec 030). Raporlanan veri başka modüllerde kalır.</summary>
public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options) : DbContext(options)
{
    public const string Schema = "reporting";

    internal DbSet<TargetProposalRow> TargetProposals => Set<TargetProposalRow>();

    internal DbSet<OfficialSettingsRow> OfficialSettings => Set<OfficialSettingsRow>();

    internal DbSet<ExportJobRow> ExportJobs => Set<ExportJobRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<TargetProposalRow>(e =>
        {
            e.ToTable("target_proposals");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.RequestedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.DecidedAt });
            e.HasIndex(x => new { x.TenantId, x.Period, x.Kind, x.Currency }).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_target_proposals_one_pending");
            e.Property(x => x.Period).HasMaxLength(20);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Currency).HasMaxLength(3);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.RequestTerminal).HasMaxLength(100);
            e.Property(x => x.RequestReasonCode).HasMaxLength(50);
            e.Property(x => x.DecisionTerminal).HasMaxLength(100);
            e.Property(x => x.DecisionReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<OfficialSettingsRow>(e =>
        {
            e.ToTable("official_settings_proposals", t =>
            {
                t.HasCheckConstraint("ck_official_settings_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_official_settings_thresholds",
                    "(threshold_try IS NULL OR threshold_try > 0) AND (threshold_eur IS NULL OR threshold_eur > 0) AND (threshold_gbp IS NULL OR threshold_gbp > 0) AND (threshold_usd IS NULL OR threshold_usd > 0)");
                t.HasCheckConstraint("ck_official_settings_tax", "tax_percent IS NULL OR (tax_percent >= 0 AND tax_percent <= 100)");
            });
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.RequestedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.DecidedAt });
            e.HasIndex(x => x.TenantId).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ux_official_settings_one_pending");
            e.Property(x => x.ThresholdTry).HasPrecision(18, 2);
            e.Property(x => x.ThresholdEur).HasPrecision(18, 2);
            e.Property(x => x.ThresholdGbp).HasPrecision(18, 2);
            e.Property(x => x.ThresholdUsd).HasPrecision(18, 2);
            e.Property(x => x.TaxPercent).HasPrecision(5, 2);
            e.Property(x => x.TaxNumber).HasMaxLength(30);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.RequestTerminal).HasMaxLength(100);
            e.Property(x => x.RequestReasonCode).HasMaxLength(50);
            e.Property(x => x.DecisionTerminal).HasMaxLength(100);
            e.Property(x => x.DecisionReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<ExportJobRow>(e =>
        {
            e.ToTable("export_jobs");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.Status, x.RequestedAt });
            e.Property(x => x.ReportCode).HasMaxLength(50);
            e.Property(x => x.Format).HasMaxLength(10);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.RequestTerminal).HasMaxLength(100);
            e.Property(x => x.RequestReasonCode).HasMaxLength(50);
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Error).HasMaxLength(500);
            e.Property(x => x.Version).IsRowVersion();
        });
    }
}

internal sealed class TargetProposalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Period { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Currency { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string Note { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class OfficialSettingsRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public bool Enabled { get; set; }

    public decimal? ThresholdTry { get; set; }

    public decimal? ThresholdEur { get; set; }

    public decimal? ThresholdGbp { get; set; }

    public decimal? ThresholdUsd { get; set; }

    public decimal? TaxPercent { get; set; }

    public string? TaxNumber { get; set; }

    public Guid RequestedBy { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class ExportJobRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string ReportCode { get; set; } = string.Empty;

    public DateOnly From { get; set; }

    public DateOnly To { get; set; }

    public string Format { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public string? FileName { get; set; }

    public string? ContentType { get; set; }

    public byte[]? Content { get; set; }

    public string? Error { get; set; }

    public uint Version { get; set; }
}
