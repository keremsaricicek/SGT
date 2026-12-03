using Microsoft.EntityFrameworkCore;

namespace Sgt.Modules.Finance.Infrastructure.Persistence;

public sealed partial class FinanceDbContext
{
    internal DbSet<FacilitySettingProposalRow> SettingProposals => Set<FacilitySettingProposalRow>();

    internal DbSet<FacilitySettingVersionRow> SettingVersions => Set<FacilitySettingVersionRow>();

    private const string Scopes = "('Vault','PlayerAccount','Marker','Crypto','CompPayout')";

    // Tesis ayarı (Spec 019 KK4): öneriler karar dışında değişmez; onaylı sürümler append-only, sürüm sırası boşluksuz (tetikleyiciler migration'da).
    private static void ConfigureSettings(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FacilitySettingProposalRow>(e =>
        {
            e.ToTable("facility_setting_proposals", t =>
            {
                t.HasCheckConstraint("ck_facility_setting_proposals_scope", $"scope IN {Scopes}");
                t.HasCheckConstraint("ck_facility_setting_proposals_status", "status IN ('Pending','Approved','Rejected')");
                t.HasCheckConstraint("ck_facility_setting_proposals_base", "base_version >= 0");
                t.HasCheckConstraint("ck_facility_setting_proposals_bounds", "NOT jsonb_path_exists(document::jsonb, '$.** ? (@.type() == \"number\" && @ > 1000000000)')"); // ayar sayısal üst sınırı (1 milyar)
                t.HasCheckConstraint("ck_facility_setting_proposals_document", "jsonb_typeof(document::jsonb) = 'object'");
                t.HasCheckConstraint("ck_facility_setting_proposals_pending", "(status = 'Pending') = (decided_by IS NULL)");
                t.HasCheckConstraint("ck_facility_setting_proposals_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                t.HasCheckConstraint("ck_facility_setting_proposals_result", "(status = 'Approved') = (result_version IS NOT NULL) AND (result_version IS NULL OR result_version = base_version + 1)");
            });
            e.HasKey(p => new { p.TenantId, p.Id });
            e.HasIndex(p => new { p.TenantId, p.RequestedAt, p.Id });
            e.HasIndex(p => new { p.TenantId, p.Scope, p.Status });
            e.Property(p => p.Version).IsRowVersion();
            e.Property(p => p.Scope).HasMaxLength(20);
            e.Property(p => p.Document).HasColumnType("text");
            e.Property(p => p.Note).HasMaxLength(1000);
            e.Property(p => p.Status).HasMaxLength(10);
            e.Property(p => p.RequestTerminal).HasMaxLength(100);
            e.Property(p => p.RequestReasonCode).HasMaxLength(50);
            e.Property(p => p.DecisionTerminal).HasMaxLength(100);
            e.Property(p => p.DecisionReasonCode).HasMaxLength(50);
        });

        modelBuilder.Entity<FacilitySettingVersionRow>(e =>
        {
            e.ToTable("facility_setting_versions", t =>
            {
                t.HasCheckConstraint("ck_facility_setting_versions_scope", $"scope IN {Scopes}");
                t.HasCheckConstraint("ck_facility_setting_versions_version", "version >= 1");
                t.HasCheckConstraint("ck_facility_setting_versions_bounds", "NOT jsonb_path_exists(document::jsonb, '$.** ? (@.type() == \"number\" && @ > 1000000000)')");
            });
            e.HasKey(v => new { v.TenantId, v.Scope, v.Version });
            e.HasIndex(v => new { v.TenantId, v.ProposalId }).IsUnique();
            e.HasOne<FacilitySettingProposalRow>().WithMany().HasForeignKey(v => new { v.TenantId, v.ProposalId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(v => v.Scope).HasMaxLength(20);
            e.Property(v => v.Document).HasColumnType("text");
        });
    }
}

internal sealed class FacilitySettingProposalRow
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; }

    public string Scope { get; set; } = string.Empty;

    public string Document { get; set; } = string.Empty;

    public int BaseVersion { get; set; }

    public string Note { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public string RequestTerminal { get; set; } = string.Empty;

    public string RequestReasonCode { get; set; } = string.Empty;

    public Guid RequestCorrelationId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public string Status { get; set; } = "Pending";

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionTerminal { get; set; }

    public string? DecisionReasonCode { get; set; }

    public Guid? DecisionCorrelationId { get; set; }

    public int? ResultVersion { get; set; }

    public uint Version { get; set; }
}

internal sealed class FacilitySettingVersionRow
{
    public Guid TenantId { get; set; }

    public string Scope { get; set; } = string.Empty;

    public int Version { get; set; }

    public string Document { get; set; } = string.Empty;

    public Guid ProposalId { get; set; }

    public Guid ApprovedBy { get; set; }

    public DateTimeOffset ApprovedAt { get; set; }
}
