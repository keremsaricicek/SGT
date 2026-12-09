using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks.Infrastructure.Messaging;

namespace Sgt.Modules.Notifications.Infrastructure.Persistence;

/// <summary>Notifications şeması (Spec 076). notifications ve notification_reads append-only'dir (tetikleyici migration'da).</summary>
public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public const string Schema = "notifications";

    internal DbSet<NotificationRow> Notifications => Set<NotificationRow>();

    internal DbSet<NotificationReadRow> Reads => Set<NotificationReadRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutboxAndInbox();

        modelBuilder.Entity<NotificationRow>(e =>
        {
            e.ToTable("notifications", t =>
            {
                t.HasCheckConstraint("ck_notifications_kind", "kind IN ('THRESHOLD_EXCEEDED','APPROVAL_PENDING','METER_DECREASE','COUNT_VARIANCE','JACKPOT_HIT','ANNOUNCEMENT','SYSTEM')");
                t.HasCheckConstraint("ck_notifications_severity", "severity IN ('Info','Warning','Critical')");
                t.HasCheckConstraint("ck_notifications_text", "length(btrim(title)) BETWEEN 1 AND 120 AND length(btrim(body)) BETWEEN 1 AND 500");
                t.HasCheckConstraint("ck_notifications_target", "target_user_id IS NULL OR target_permission IS NULL");
            });
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Kind, r.SourceKey }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.CreatedAt, r.Id });
            e.Property(r => r.Kind).HasMaxLength(30);
            e.Property(r => r.Severity).HasMaxLength(10);
            e.Property(r => r.Title).HasMaxLength(120);
            e.Property(r => r.Body).HasMaxLength(500);
            e.Property(r => r.TargetPermission).HasMaxLength(100);
            e.Property(r => r.SourceKey).HasMaxLength(100);
        });

        modelBuilder.Entity<NotificationReadRow>(e =>
        {
            e.ToTable("notification_reads");
            e.HasKey(r => new { r.TenantId, r.NotificationId, r.UserId });
            e.HasIndex(r => new { r.TenantId, r.UserId });
        });
    }
}

internal sealed class NotificationRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Severity { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public Guid? TargetUserId { get; set; }

    public string? TargetPermission { get; set; }

    public string SourceKey { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class NotificationReadRow
{
    public Guid TenantId { get; set; }

    public Guid NotificationId { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset ReadAt { get; set; }
}
