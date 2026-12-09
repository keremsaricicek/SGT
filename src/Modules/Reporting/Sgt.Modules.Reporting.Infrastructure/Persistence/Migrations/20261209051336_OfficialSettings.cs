using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfficialSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "official_settings_proposals",
                schema: "reporting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    threshold_try = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    threshold_eur = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    threshold_gbp = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    threshold_usd = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    tax_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    tax_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_official_settings_proposals", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_official_settings_status", "status IN ('Pending','Approved','Rejected')");
                    table.CheckConstraint("ck_official_settings_tax", "tax_percent IS NULL OR (tax_percent >= 0 AND tax_percent <= 100)");
                    table.CheckConstraint("ck_official_settings_thresholds", "(threshold_try IS NULL OR threshold_try > 0) AND (threshold_eur IS NULL OR threshold_eur > 0) AND (threshold_gbp IS NULL OR threshold_gbp > 0) AND (threshold_usd IS NULL OR threshold_usd > 0)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_official_settings_proposals_tenant_id_requested_at_id",
                schema: "reporting",
                table: "official_settings_proposals",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_official_settings_proposals_tenant_id_status_decided_at",
                schema: "reporting",
                table: "official_settings_proposals",
                columns: new[] { "tenant_id", "status", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "ux_official_settings_one_pending",
                schema: "reporting",
                table: "official_settings_proposals",
                column: "tenant_id",
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.Sql(@"
ALTER TABLE reporting.official_settings_proposals ADD CONSTRAINT ck_official_settings_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status <> 'Pending' AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decision_terminal IS NOT NULL AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL));

-- Öneri silinmez; yalnız Pending'den karar ile çıkar, talep alanları değişmez (Spec 081).
CREATE FUNCTION reporting.guard_official_settings() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'reporting.official_settings_proposals: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'reporting.official_settings_proposals: karar verilmiş öneri değiştirilemez';
    END IF;
    IF NEW.status = 'Pending' THEN
        RAISE EXCEPTION 'reporting.official_settings_proposals: bekleyen öneri yalnız karar ile güncellenir';
    END IF;
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.enabled <> OLD.enabled
       OR NEW.threshold_try IS DISTINCT FROM OLD.threshold_try OR NEW.threshold_eur IS DISTINCT FROM OLD.threshold_eur
       OR NEW.threshold_gbp IS DISTINCT FROM OLD.threshold_gbp OR NEW.threshold_usd IS DISTINCT FROM OLD.threshold_usd
       OR NEW.tax_percent IS DISTINCT FROM OLD.tax_percent OR NEW.tax_number IS DISTINCT FROM OLD.tax_number
       OR NEW.requested_by <> OLD.requested_by OR NEW.request_terminal <> OLD.request_terminal
       OR NEW.request_reason_code <> OLD.request_reason_code OR NEW.request_correlation_id <> OLD.request_correlation_id OR NEW.requested_at <> OLD.requested_at THEN
        RAISE EXCEPTION 'reporting.official_settings_proposals: talep alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER official_settings_guard BEFORE UPDATE OR DELETE ON reporting.official_settings_proposals FOR EACH ROW EXECUTE FUNCTION reporting.guard_official_settings();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS official_settings_guard ON reporting.official_settings_proposals;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS reporting.guard_official_settings();");

            migrationBuilder.DropTable(
                name: "official_settings_proposals",
                schema: "reporting");
        }
    }
}
