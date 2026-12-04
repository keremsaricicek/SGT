using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

public sealed partial class HrDbContext
{
    internal DbSet<GamingBanRow> GamingBans => Set<GamingBanRow>();

    internal DbSet<BlacklistRow> Blacklist => Set<BlacklistRow>();

    internal DbSet<BackgroundCheckRow> BackgroundChecks => Set<BackgroundCheckRow>();

    internal DbSet<PerformanceRow> PerformanceReviews => Set<PerformanceRow>();

    internal DbSet<DisciplineRow> DisciplineRecords => Set<DisciplineRow>();

    internal DbSet<CandidateRow> Candidates => Set<CandidateRow>();

    internal DbSet<CandidateStageRow> CandidateStages => Set<CandidateStageRow>();

    private static void ConfigureCasino(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GamingBanRow>(e =>
        {
            e.ToTable("staff_gaming_bans");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.AddedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId }).IsUnique().HasFilter("removed_at IS NULL").HasDatabaseName("ux_staff_gaming_bans_one_active");
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Reason).HasMaxLength(200);
            ConfigureRemovable(e);
        });

        modelBuilder.Entity<BlacklistRow>(e =>
        {
            e.ToTable("staff_blacklist");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.AddedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.DocumentType, r.DocumentBlindIndex }).IsUnique().HasFilter("removed_at IS NULL").HasDatabaseName("ux_staff_blacklist_one_active");
            e.Property(r => r.DocumentType).HasMaxLength(20);
            e.Property(r => r.DocumentBlindIndex).HasMaxLength(100);
            e.Property(r => r.FirstName).HasMaxLength(100);
            e.Property(r => r.LastName).HasMaxLength(100);
            e.Property(r => r.Reason).HasMaxLength(200);
            ConfigureRemovable(e);
        });

        modelBuilder.Entity<BackgroundCheckRow>(e =>
        {
            e.ToTable("background_checks");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RecordedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId });
            e.HasIndex(r => new { r.TenantId, r.CandidateId });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CandidateRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.CandidateId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.Result).HasMaxLength(8);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<PerformanceRow>(e =>
        {
            e.ToTable("performance_reviews");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RecordedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Comment).HasMaxLength(500);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<DisciplineRow>(e =>
        {
            e.ToTable("discipline_records");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RecordedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.Description).HasMaxLength(500);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<CandidateRow>(e =>
        {
            e.ToTable("candidates");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.CreatedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Stage, r.CreatedAt });
            e.Property(r => r.FirstName).HasMaxLength(100);
            e.Property(r => r.LastName).HasMaxLength(100);
            e.Property(r => r.Position).HasMaxLength(100);
            e.Property(r => r.Stage).HasMaxLength(10);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<CandidateStageRow>(e =>
        {
            e.ToTable("candidate_stage_changes");
            e.HasKey(r => new { r.TenantId, r.CandidateId, r.Seq });
            e.HasOne<CandidateRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.CandidateId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.FromStage).HasMaxLength(10);
            e.Property(r => r.ToStage).HasMaxLength(10);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });
    }

    private static void ConfigureRemovable<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> e)
        where T : RemovableRow
    {
        e.Property(r => r.Terminal).HasMaxLength(100);
        e.Property(r => r.ReasonCode).HasMaxLength(50);
        e.Property(r => r.RemovedTerminal).HasMaxLength(100);
        e.Property(r => r.RemovedReasonCode).HasMaxLength(50);
        e.Property(r => r.Version).IsRowVersion();
    }
}

/// <summary>Eklenen (actor = ekleyen) ve dört gözle kaldırılan kayıt alanları.</summary>
internal abstract class RemovableRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    public Guid? RemovedBy { get; set; }

    public DateTimeOffset? RemovedAt { get; set; }

    public string? RemovedTerminal { get; set; }

    public string? RemovedReasonCode { get; set; }

    public Guid? RemovedCorrelationId { get; set; }

    public uint Version { get; set; }
}

internal sealed class GamingBanRow : RemovableRow
{
    public Guid EmployeeId { get; set; }

    public string Reason { get; set; } = string.Empty;
}

internal sealed class BlacklistRow : RemovableRow
{
    public string DocumentType { get; set; } = string.Empty;

    public string DocumentBlindIndex { get; set; } = string.Empty;

    public string DocumentEncrypted { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;
}

internal sealed class BackgroundCheckRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid? EmployeeId { get; set; }

    public Guid? CandidateId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Result { get; set; } = string.Empty;

    public DateOnly? ValidUntil { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class PerformanceRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public int Score { get; set; }

    public string Comment { get; set; } = string.Empty;

    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class DisciplineRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public DateOnly Date { get; set; }

    public string Description { get; set; } = string.Empty;

    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class CandidateRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string? ContactEncrypted { get; set; }

    public string Position { get; set; } = string.Empty;

    public string Stage { get; set; } = string.Empty;

    public int Revision { get; set; }

    public Guid? HiredEmployeeId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class CandidateStageRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid CandidateId { get; set; }

    public int Seq { get; set; }

    public string? FromStage { get; set; }

    public string ToStage { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}
