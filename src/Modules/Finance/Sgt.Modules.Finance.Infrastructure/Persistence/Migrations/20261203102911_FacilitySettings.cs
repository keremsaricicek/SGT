using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FacilitySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "facility_setting_proposals",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    document = table.Column<string>(type: "text", nullable: false),
                    base_version = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    request_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_version = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_facility_setting_proposals", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_facility_setting_proposals_base", "base_version >= 0");
                    table.CheckConstraint("ck_facility_setting_proposals_bounds", "NOT jsonb_path_exists(document::jsonb, '$.** ? (@.type() == \"number\" && @ > 1000000000)')");
                    table.CheckConstraint("ck_facility_setting_proposals_document", "jsonb_typeof(document::jsonb) = 'object'");
                    table.CheckConstraint("ck_facility_setting_proposals_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_facility_setting_proposals_pending", "(status = 'Pending') = (decided_by IS NULL)");
                    table.CheckConstraint("ck_facility_setting_proposals_result", "(status = 'Approved') = (result_version IS NOT NULL) AND (result_version IS NULL OR result_version = base_version + 1)");
                    table.CheckConstraint("ck_facility_setting_proposals_scope", "scope IN ('Vault','PlayerAccount','Marker','Crypto','CompPayout')");
                    table.CheckConstraint("ck_facility_setting_proposals_status", "status IN ('Pending','Approved','Rejected')");
                });

            migrationBuilder.CreateTable(
                name: "facility_setting_versions",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    document = table.Column<string>(type: "text", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_facility_setting_versions", x => new { x.tenant_id, x.scope, x.version });
                    table.CheckConstraint("ck_facility_setting_versions_bounds", "NOT jsonb_path_exists(document::jsonb, '$.** ? (@.type() == \"number\" && @ > 1000000000)')");
                    table.CheckConstraint("ck_facility_setting_versions_scope", "scope IN ('Vault','PlayerAccount','Marker','Crypto','CompPayout')");
                    table.CheckConstraint("ck_facility_setting_versions_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_facility_setting_versions_facility_setting_proposals_tenant",
                        columns: x => new { x.tenant_id, x.proposal_id },
                        principalSchema: "finance",
                        principalTable: "facility_setting_proposals",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_facility_setting_proposals_tenant_id_requested_at_id",
                schema: "finance",
                table: "facility_setting_proposals",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_facility_setting_proposals_tenant_id_scope_status",
                schema: "finance",
                table: "facility_setting_proposals",
                columns: new[] { "tenant_id", "scope", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_facility_setting_versions_tenant_id_proposal_id",
                schema: "finance",
                table: "facility_setting_versions",
                columns: new[] { "tenant_id", "proposal_id" },
                unique: true);

            migrationBuilder.Sql(@"
-- Öneri: istek alanları değişmez; yalnız Pending'den karar (Approved/Rejected) ve karar alanları; karar verilmiş öneri değişmez, silinemez.
CREATE FUNCTION finance.guard_facility_setting_proposal() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'finance.facility_setting_proposals append-only: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'finance.facility_setting_proposals: karar verilmiş öneri değişmez';
    END IF;
    IF (NEW.tenant_id, NEW.id, NEW.scope, NEW.document, NEW.base_version, NEW.note, NEW.requested_by, NEW.request_terminal, NEW.request_reason_code,
        NEW.request_correlation_id, NEW.requested_at)
       IS DISTINCT FROM
       (OLD.tenant_id, OLD.id, OLD.scope, OLD.document, OLD.base_version, OLD.note, OLD.requested_by, OLD.request_terminal, OLD.request_reason_code,
        OLD.request_correlation_id, OLD.requested_at) THEN
        RAISE EXCEPTION 'finance.facility_setting_proposals: istek alanları değişmez';
    END IF;
    IF NEW.status NOT IN ('Approved', 'Rejected') THEN
        RAISE EXCEPTION 'finance.facility_setting_proposals: geçersiz durum geçişi';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER facility_setting_proposals_guard BEFORE UPDATE OR DELETE ON finance.facility_setting_proposals
FOR EACH ROW EXECUTE FUNCTION finance.guard_facility_setting_proposal();

-- Onaylı sürümler değişmez ve silinmez.
CREATE TRIGGER facility_setting_versions_append_only BEFORE UPDATE OR DELETE ON finance.facility_setting_versions
FOR EACH ROW EXECUTE FUNCTION finance.reject_value_record_mutation();

-- Sürüm satırı onaylı öneriye (kapsam, belge, sürüm, onaylayan) uyar ve sürüm sırası boşluksuzdur; onaylı öneri sürüm satırı olmadan kalmaz.
CREATE FUNCTION finance.check_facility_setting_version() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM finance.facility_setting_proposals p
        WHERE p.tenant_id = NEW.tenant_id AND p.id = NEW.proposal_id AND p.status = 'Approved' AND p.scope = NEW.scope
          AND p.document = NEW.document AND p.result_version = NEW.version AND p.decided_by = NEW.approved_by)
       OR NEW.version <> (SELECT count(*) FROM finance.facility_setting_versions v WHERE v.tenant_id = NEW.tenant_id AND v.scope = NEW.scope) THEN
        RAISE EXCEPTION 'Ayar sürümü onaylı öneriyle uyuşmuyor veya sürüm sırası boşluklu: % %', NEW.scope, NEW.version;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER facility_setting_versions_consistency AFTER INSERT ON finance.facility_setting_versions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_facility_setting_version();

CREATE FUNCTION finance.check_facility_setting_has_version() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'Approved' AND NOT EXISTS (
        SELECT 1 FROM finance.facility_setting_versions v
        WHERE v.tenant_id = NEW.tenant_id AND v.scope = NEW.scope AND v.version = NEW.result_version AND v.proposal_id = NEW.id) THEN
        RAISE EXCEPTION 'Onaylı ayar önerisinin sürüm satırı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER facility_setting_proposals_has_version AFTER UPDATE ON finance.facility_setting_proposals
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_facility_setting_has_version();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Onaylı ayar sürümü (değer kaydı) varken geri dönülmez; silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.facility_setting_versions) THEN
        RAISE EXCEPTION 'Onaylı tesis ayarı sürümü var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS facility_setting_proposals_has_version ON finance.facility_setting_proposals;
DROP TRIGGER IF EXISTS facility_setting_versions_consistency ON finance.facility_setting_versions;
DROP TRIGGER IF EXISTS facility_setting_versions_append_only ON finance.facility_setting_versions;");

            migrationBuilder.DropTable(
                name: "facility_setting_versions",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "facility_setting_proposals",
                schema: "finance");

            migrationBuilder.Sql(@"
DROP FUNCTION IF EXISTS finance.check_facility_setting_has_version();
DROP FUNCTION IF EXISTS finance.check_facility_setting_version();
DROP FUNCTION IF EXISTS finance.guard_facility_setting_proposal();");
        }
    }
}
