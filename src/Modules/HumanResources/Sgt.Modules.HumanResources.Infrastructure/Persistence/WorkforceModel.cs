using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

public sealed partial class HrDbContext
{
    internal DbSet<ShiftRow> Shifts => Set<ShiftRow>();

    internal DbSet<StaffCardRow> StaffCards => Set<StaffCardRow>();

    internal DbSet<AttendanceRow> Attendance => Set<AttendanceRow>();

    internal DbSet<LeaveRow> Leaves => Set<LeaveRow>();

    internal DbSet<OvertimeRow> Overtime => Set<OvertimeRow>();

    private static void ConfigureWorkforce(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShiftRow>(e =>
        {
            e.ToTable("shifts");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.StartsAt });
            e.HasIndex(r => new { r.TenantId, r.StartsAt, r.Id });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Area).HasMaxLength(60);
            e.Property(r => r.Status).HasMaxLength(12);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<StaffCardRow>(e =>
        {
            e.ToTable("staff_cards");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.CardBlindIndex }).IsUnique().HasFilter("is_active").HasDatabaseName("ux_staff_cards_active_card");
            e.HasIndex(r => new { r.TenantId, r.EmployeeId }).IsUnique().HasFilter("is_active").HasDatabaseName("ux_staff_cards_one_active");
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.CardBlindIndex).HasMaxLength(100);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<AttendanceRow>(e =>
        {
            e.ToTable("attendance_records");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.Seq }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.At, r.Id });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Direction).HasMaxLength(3);
            e.Property(r => r.Source).HasMaxLength(6);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<LeaveRow>(e =>
        {
            e.ToTable("leave_requests");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.StartDate });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Kind).HasMaxLength(10);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<OvertimeRow>(e =>
        {
            e.ToTable("overtime_requests");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.RequestedAt, r.Id });
            e.HasIndex(r => new { r.TenantId, r.WorkDate }).HasFilter("status = 'Approved'").HasDatabaseName("ix_overtime_tenant_work_date"); // rapor: onaylı mesai aralığı
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.WorkDate }).IsUnique().HasFilter("status IN ('Pending','Approved')").HasDatabaseName("ux_overtime_one_active_per_day");
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            ConfigureDecision(e);
        });
    }

    private static void ConfigureDecision<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> e)
        where T : DecisionRow
    {
        e.Property(r => r.Status).HasMaxLength(10);
        e.Property(r => r.Terminal).HasMaxLength(100);
        e.Property(r => r.ReasonCode).HasMaxLength(50);
        e.Property(r => r.DecisionTerminal).HasMaxLength(100);
        e.Property(r => r.DecisionReasonCode).HasMaxLength(50);
        e.Property(r => r.Version).IsRowVersion();
    }
}

internal sealed class ShiftRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    public string Area { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class StaffCardRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public string CardEncrypted { get; set; } = string.Empty;

    public string CardBlindIndex { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class AttendanceRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public long Seq { get; set; }

    public string Direction { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    public string Source { get; set; } = string.Empty;
}

internal sealed class LeaveRow : DecisionRow
{
    public Guid EmployeeId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }
}

internal sealed class OvertimeRow : DecisionRow
{
    public Guid EmployeeId { get; set; }

    public DateOnly WorkDate { get; set; }

    public int Minutes { get; set; }
}
