using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Audit.Infrastructure.Persistence;

/// <summary>Audit modülünün şeması. audit_entries append-only'dir (tetikleyici, KK7).</summary>
public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    public const string Schema = "audit";

    internal DbSet<AuditEntryRow> Entries => Set<AuditEntryRow>();

    internal DbSet<IncidentRow> Incidents => Set<IncidentRow>();

    internal DbSet<IncidentNoteRow> IncidentNotes => Set<IncidentNoteRow>();

    internal DbSet<IncidentEventRow> IncidentEvents => Set<IncidentEventRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<AuditEntryRow>(e =>
        {
            e.ToTable("audit_entries");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.OccurredAt });
            e.HasIndex(x => new { x.TenantId, x.CorrelationId });
            e.HasIndex(x => new { x.TenantId, x.ActorId, x.OccurredAt });
            e.Property(x => x.EventType).HasMaxLength(300);
            e.Property(x => x.Summary).HasMaxLength(1000);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<IncidentRow>(e =>
        {
            e.ToTable("incidents", t =>
            {
                t.HasCheckConstraint("ck_incidents_status", "status IN ('Open','ClosePending','Closed')");
                t.HasCheckConstraint("ck_incidents_category", "category IN ('Cheating','Theft','Dispute','Safety','Procedure','Other')");
                t.HasCheckConstraint("ck_incidents_severity", "severity IN ('Low','Medium','High')");
                t.HasCheckConstraint("ck_incidents_close_status", "close_status IS NULL OR close_status IN ('Pending','Approved','Rejected')");
            });
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.OpenedAt, x.Id });
            e.HasIndex(x => new { x.TenantId, x.Status, x.OpenedAt });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Category).HasMaxLength(20);
            e.Property(x => x.Severity).HasMaxLength(10);
            e.Property(x => x.Location).HasMaxLength(100);
            e.Property(x => x.CameraRef).HasMaxLength(100);
            e.Property(x => x.PlayerNumber).HasMaxLength(30);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.OpenTerminal).HasMaxLength(100);
            e.Property(x => x.OpenReasonCode).HasMaxLength(50);
            e.Property(x => x.Resolution).HasMaxLength(2000);
            e.Property(x => x.CloseStatus).HasMaxLength(10);
            e.Property(x => x.CloseRequestTerminal).HasMaxLength(100);
            e.Property(x => x.CloseRequestReasonCode).HasMaxLength(50);
            e.Property(x => x.CloseDecisionTerminal).HasMaxLength(100);
            e.Property(x => x.CloseDecisionReasonCode).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
        });

        modelBuilder.Entity<IncidentNoteRow>(e =>
        {
            e.ToTable("incident_notes");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.IncidentId, x.At });
            e.HasOne<IncidentRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.IncidentId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Text).HasMaxLength(1000);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<IncidentEventRow>(e =>
        {
            e.ToTable("incident_events");
            e.HasKey(x => new { x.TenantId, x.Id });
            e.HasIndex(x => new { x.TenantId, x.IncidentId, x.At });
            e.HasOne<IncidentRow>().WithMany().HasForeignKey(x => new { x.TenantId, x.IncidentId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Text).HasMaxLength(2000);
            e.Property(x => x.Terminal).HasMaxLength(100);
            e.Property(x => x.ReasonCode).HasMaxLength(50);
        });
    }
}

internal sealed class IncidentRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Severity { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;

    public string? CameraRef { get; set; }

    public string? PlayerNumber { get; set; }

    public string Description { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid OpenedBy { get; set; }

    public string OpenTerminal { get; set; } = string.Empty;

    public string OpenReasonCode { get; set; } = string.Empty;

    public Guid OpenCorrelationId { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public string? Resolution { get; set; }

    public string? CloseStatus { get; set; }

    public Guid? CloseRequestedBy { get; set; }

    public DateTimeOffset? CloseRequestedAt { get; set; }

    public string? CloseRequestTerminal { get; set; }

    public string? CloseRequestReasonCode { get; set; }

    public Guid? CloseRequestCorrelationId { get; set; }

    public Guid? CloseDecidedBy { get; set; }

    public DateTimeOffset? CloseDecidedAt { get; set; }

    public string? CloseDecisionTerminal { get; set; }

    public string? CloseDecisionReasonCode { get; set; }

    public Guid? CloseDecisionCorrelationId { get; set; }

    public int Touch { get; set; }

    public uint Version { get; set; }
}

internal sealed class IncidentNoteRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    public string Text { get; set; } = string.Empty;

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class IncidentEventRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string? Text { get; set; }

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset At { get; set; }
}

internal sealed class AuditEntryRow
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public Guid ActorId { get; set; }

    public string Terminal { get; set; } = string.Empty;

    public string ReasonCode { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
