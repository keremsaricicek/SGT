using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Reporting.Infrastructure.Persistence;

/// <summary>Reporting şeması: yalnız hedef/bütçe önerileri (Spec 030). Raporlanan veri başka modüllerde kalır.</summary>
public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options) : DbContext(options)
{
    public const string Schema = "reporting";

    internal DbSet<TargetProposalRow> TargetProposals => Set<TargetProposalRow>();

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
