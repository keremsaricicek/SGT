using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

public sealed partial class HrDbContext
{
    private static void ConfigureStaff(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EmployeeRow>(e =>
        {
            e.ToTable("employees");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.Sequence }).IsUnique();
            e.HasIndex(r => new { r.TenantId, r.DocumentType, r.DocumentBlindIndex }).IsUnique().HasDatabaseName("ux_employees_document");
            e.HasIndex(r => new { r.TenantId, r.LastName, r.FirstName });
            e.HasIndex(r => new { r.TenantId, r.LinkedPlayerId }).IsUnique().HasFilter("linked_player_id IS NOT NULL").HasDatabaseName("ux_employees_linked_player");
            e.Property(r => r.Number).HasMaxLength(12);
            e.Property(r => r.FirstName).HasMaxLength(100);
            e.Property(r => r.LastName).HasMaxLength(100);
            e.Property(r => r.Nationality).HasColumnType("char(2)");
            e.Property(r => r.DocumentType).HasMaxLength(20);
            e.Property(r => r.DocumentBlindIndex).HasMaxLength(100);
            e.Property(r => r.Status).HasMaxLength(12);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<EmployeeAnonymizationRow>(e =>
        {
            e.ToTable("employee_anonymizations", t => t.HasCheckConstraint("ck_employee_anonymizations_status", "status IN ('Pending','Approved','Rejected')"));
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.RequestedAt });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId }).IsUnique().HasFilter("status IN ('Pending','Approved')").HasDatabaseName("ux_employee_anonymizations_one_active");
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            ConfigureDecision(e);
        });

        modelBuilder.Entity<ContractRow>(e =>
        {
            e.ToTable("contracts");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.StartDate });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Position).HasMaxLength(100);
            e.Property(r => r.Department).HasMaxLength(100);
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.Currency).HasColumnType("char(3)");
            e.Property(r => r.MonthlyGross).HasPrecision(18, 2);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<EmployeeDocumentRow>(e =>
        {
            e.ToTable("employee_documents");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.UploadedAt });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.FileName).HasMaxLength(200);
            e.Property(r => r.ContentType).HasMaxLength(50);
            e.Property(r => r.Sha256).HasMaxLength(64);
            e.Property(r => r.StorageKey).HasMaxLength(120);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
            e.Property(r => r.Version).IsRowVersion();
        });

        modelBuilder.Entity<CredentialRow>(e =>
        {
            e.ToTable("credentials");
            e.HasKey(r => new { r.TenantId, r.Id });
            e.HasIndex(r => new { r.TenantId, r.EmployeeId, r.Kind, r.ExpiresOn });
            e.HasIndex(r => new { r.TenantId, r.ExpiresOn, r.Id });
            e.HasOne<EmployeeRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.EmployeeId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(r => r.Kind).HasMaxLength(12);
            e.Property(r => r.Label).HasMaxLength(100);
            e.Property(r => r.Terminal).HasMaxLength(100);
            e.Property(r => r.ReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<CredentialWarningRow>(e =>
        {
            e.ToTable("credential_warnings");
            e.HasKey(r => new { r.TenantId, r.CredentialId, r.ThresholdDays });
            e.HasOne<CredentialRow>().WithMany().HasForeignKey(r => new { r.TenantId, r.CredentialId }).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EmployeeCounterRow>(e =>
        {
            e.ToTable("employee_counters");
            e.HasKey(r => r.TenantId);
        });
    }
}

internal sealed class EmployeeRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public long Sequence { get; set; }

    public string Number { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public DateOnly BirthDate { get; set; }

    public string Nationality { get; set; } = string.Empty;

    public string DocumentType { get; set; } = string.Empty;

    public string DocumentBlindIndex { get; set; } = string.Empty;

    public string DocumentEncrypted { get; set; } = string.Empty;

    public string? PhoneEncrypted { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateOnly HireDate { get; set; }

    public DateOnly? TerminationDate { get; set; }

    public Guid? LinkedPlayerId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? AnonymizedAt { get; set; }

    public DateTimeOffset? TerminatedRecordedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class EmployeeAnonymizationRow : DecisionRow
{
    public Guid EmployeeId { get; set; }
}

internal sealed class ContractRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public string Position { get; set; } = string.Empty;

    public string Department { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public decimal MonthlyGross { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class EmployeeDocumentRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public string StorageKey { get; set; } = string.Empty;

    public bool IsArchived { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    public uint Version { get; set; }
}

internal sealed class CredentialRow : AuditedRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public DateOnly? IssuedOn { get; set; }

    public DateOnly ExpiresOn { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class CredentialWarningRow
{
    public Guid TenantId { get; set; }

    public Guid CredentialId { get; set; }

    public int ThresholdDays { get; set; }

    public Guid EventId { get; set; }

    public DateTimeOffset SentAt { get; set; }
}

internal sealed class EmployeeCounterRow
{
    public Guid TenantId { get; set; }

    public long LastNumber { get; set; }
}
