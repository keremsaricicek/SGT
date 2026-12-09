using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Casino : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "candidates",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    contact_encrypted = table.Column<string>(type: "text", nullable: true),
                    position = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    stage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    hired_employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidates", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "discipline_records",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discipline_records", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_discipline_records_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "performance_reviews",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: false),
                    period_end = table.Column<DateOnly>(type: "date", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_performance_reviews", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_performance_reviews_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_blacklist",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    document_blind_index = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    document_encrypted = table.Column<string>(type: "text", nullable: false),
                    first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    removed_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    removed_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    removed_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_blacklist", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "staff_gaming_bans",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    removed_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    removed_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    removed_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_gaming_bans", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_staff_gaming_bans_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "background_checks",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    result = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_background_checks", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_background_checks_candidates_tenant_id_candidate_id",
                        columns: x => new { x.tenant_id, x.candidate_id },
                        principalSchema: "hr",
                        principalTable: "candidates",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_background_checks_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "candidate_stage_changes",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    from_stage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    to_stage = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_candidate_stage_changes", x => new { x.tenant_id, x.candidate_id, x.seq });
                    table.ForeignKey(
                        name: "fk_candidate_stage_changes_candidates_tenant_id_candidate_id",
                        columns: x => new { x.tenant_id, x.candidate_id },
                        principalSchema: "hr",
                        principalTable: "candidates",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_background_checks_tenant_id_candidate_id",
                schema: "hr",
                table: "background_checks",
                columns: new[] { "tenant_id", "candidate_id" });

            migrationBuilder.CreateIndex(
                name: "ix_background_checks_tenant_id_employee_id",
                schema: "hr",
                table: "background_checks",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_background_checks_tenant_id_recorded_at_id",
                schema: "hr",
                table: "background_checks",
                columns: new[] { "tenant_id", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_candidates_tenant_id_created_at_id",
                schema: "hr",
                table: "candidates",
                columns: new[] { "tenant_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_candidates_tenant_id_stage_created_at",
                schema: "hr",
                table: "candidates",
                columns: new[] { "tenant_id", "stage", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_discipline_records_tenant_id_employee_id",
                schema: "hr",
                table: "discipline_records",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_discipline_records_tenant_id_recorded_at_id",
                schema: "hr",
                table: "discipline_records",
                columns: new[] { "tenant_id", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_performance_reviews_tenant_id_employee_id",
                schema: "hr",
                table: "performance_reviews",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_performance_reviews_tenant_id_recorded_at_id",
                schema: "hr",
                table: "performance_reviews",
                columns: new[] { "tenant_id", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_blacklist_tenant_id_added_at_id",
                schema: "hr",
                table: "staff_blacklist",
                columns: new[] { "tenant_id", "added_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_staff_blacklist_one_active",
                schema: "hr",
                table: "staff_blacklist",
                columns: new[] { "tenant_id", "document_type", "document_blind_index" },
                unique: true,
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_staff_gaming_bans_tenant_id_added_at_id",
                schema: "hr",
                table: "staff_gaming_bans",
                columns: new[] { "tenant_id", "added_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_staff_gaming_bans_one_active",
                schema: "hr",
                table: "staff_gaming_bans",
                columns: new[] { "tenant_id", "employee_id" },
                unique: true,
                filter: "removed_at IS NULL");
            // Kısıtlar ve tetikleyiciler (Spec 040): CHECK listeleri, append-only kayıtlar, dört gözlü kaldırma, aday aşama makinesi.
            migrationBuilder.Sql(@"
ALTER TABLE hr.staff_gaming_bans ADD CONSTRAINT ck_staff_gaming_bans_removal CHECK ((removed_at IS NULL) = (removed_by IS NULL));
ALTER TABLE hr.staff_blacklist
    ADD CONSTRAINT ck_staff_blacklist_removal CHECK ((removed_at IS NULL) = (removed_by IS NULL)),
    ADD CONSTRAINT ck_staff_blacklist_type CHECK (document_type IN ('NationalId','Passport','ResidencePermit'));
ALTER TABLE hr.background_checks
    ADD CONSTRAINT ck_background_checks_subject CHECK ((employee_id IS NOT NULL) <> (candidate_id IS NOT NULL)),
    ADD CONSTRAINT ck_background_checks_kind CHECK (kind IN ('Criminal','Reference','Credit','Licensing')),
    ADD CONSTRAINT ck_background_checks_result CHECK (result IN ('Pending','Passed','Failed'));
ALTER TABLE hr.performance_reviews
    ADD CONSTRAINT ck_performance_score CHECK (score BETWEEN 1 AND 5),
    ADD CONSTRAINT ck_performance_period CHECK (period_end >= period_start);
ALTER TABLE hr.discipline_records ADD CONSTRAINT ck_discipline_kind CHECK (kind IN ('Verbal','Written','Final','Suspension'));
ALTER TABLE hr.candidates
    ADD CONSTRAINT ck_candidates_stage CHECK (stage IN ('Applied','Interview','Offer','Hired','Rejected','Withdrawn')),
    ADD CONSTRAINT ck_candidates_hired CHECK ((stage = 'Hired') = (hired_employee_id IS NOT NULL));
ALTER TABLE hr.candidate_stage_changes
    ADD CONSTRAINT ck_candidate_stage_values CHECK (to_stage IN ('Applied','Interview','Offer','Hired','Rejected','Withdrawn') AND seq >= 1);

CREATE TRIGGER background_checks_append_only BEFORE UPDATE OR DELETE ON hr.background_checks FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER performance_reviews_append_only BEFORE UPDATE OR DELETE ON hr.performance_reviews FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER discipline_records_append_only BEFORE UPDATE OR DELETE ON hr.discipline_records FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER candidate_stage_changes_append_only BEFORE UPDATE OR DELETE ON hr.candidate_stage_changes FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER candidates_no_delete BEFORE DELETE ON hr.candidates FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();

CREATE FUNCTION hr.guard_staff_gaming_bans() RETURNS trigger AS $$
BEGIN
    IF OLD.removed_at IS NOT NULL OR NEW.removed_at IS NULL OR NEW.removed_by IS NULL OR NEW.removed_by = OLD.actor_id
       OR ROW(NEW.tenant_id, NEW.id, NEW.added_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.employee_id, NEW.reason) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.added_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.employee_id, OLD.reason) THEN
        RAISE EXCEPTION 'staff_gaming_bans: yalnız ekleyenden farklı kişi bir kez kaldırabilir; diğer alanlar değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER staff_gaming_bans_guard BEFORE UPDATE ON hr.staff_gaming_bans
FOR EACH ROW EXECUTE FUNCTION hr.guard_staff_gaming_bans();
CREATE TRIGGER staff_gaming_bans_no_delete BEFORE DELETE ON hr.staff_gaming_bans FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE FUNCTION hr.guard_staff_blacklist() RETURNS trigger AS $$
BEGIN
    IF OLD.removed_at IS NOT NULL OR NEW.removed_at IS NULL OR NEW.removed_by IS NULL OR NEW.removed_by = OLD.actor_id
       OR ROW(NEW.tenant_id, NEW.id, NEW.added_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.document_type, NEW.document_blind_index, NEW.document_encrypted, NEW.first_name, NEW.last_name, NEW.reason) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.added_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.document_type, OLD.document_blind_index, OLD.document_encrypted, OLD.first_name, OLD.last_name, OLD.reason) THEN
        RAISE EXCEPTION 'staff_blacklist: yalnız ekleyenden farklı kişi bir kez kaldırabilir; diğer alanlar değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER staff_blacklist_guard BEFORE UPDATE ON hr.staff_blacklist
FOR EACH ROW EXECUTE FUNCTION hr.guard_staff_blacklist();
CREATE TRIGGER staff_blacklist_no_delete BEFORE DELETE ON hr.staff_blacklist FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();

-- Aday: açık aşamadan geçerli geçişle, revizyon +1; kapalı aşama (Hired/Rejected/Withdrawn) değişmez; kimlik/kişi alanları değişmez.
CREATE FUNCTION hr.guard_candidates() RETURNS trigger AS $$
BEGIN
    IF ROW(NEW.tenant_id, NEW.id, NEW.first_name, NEW.last_name, NEW.contact_encrypted, NEW.position, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.first_name, OLD.last_name, OLD.contact_encrypted, OLD.position, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id)
       OR NEW.revision <> OLD.revision + 1
       OR NOT (
            (OLD.stage = 'Applied' AND NEW.stage IN ('Interview','Rejected','Withdrawn'))
         OR (OLD.stage = 'Interview' AND NEW.stage IN ('Offer','Rejected','Withdrawn'))
         OR (OLD.stage = 'Offer' AND NEW.stage IN ('Hired','Rejected','Withdrawn'))) THEN
        RAISE EXCEPTION 'candidates: geçersiz aşama geçişi veya değiştirilemez alan';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER candidates_guard BEFORE UPDATE ON hr.candidates
FOR EACH ROW EXECUTE FUNCTION hr.guard_candidates();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Casino/gelişim kaydı (denetim kanıtı) varken geri dönülmez; kayıtlar silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hr.staff_gaming_bans) OR EXISTS (SELECT 1 FROM hr.staff_blacklist) OR EXISTS (SELECT 1 FROM hr.background_checks)
       OR EXISTS (SELECT 1 FROM hr.performance_reviews) OR EXISTS (SELECT 1 FROM hr.discipline_records) OR EXISTS (SELECT 1 FROM hr.candidates) THEN
        RAISE EXCEPTION 'İK casino/gelişim kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS candidates_guard ON hr.candidates;
DROP FUNCTION IF EXISTS hr.guard_candidates();
DROP TRIGGER IF EXISTS staff_blacklist_guard ON hr.staff_blacklist;
DROP FUNCTION IF EXISTS hr.guard_staff_blacklist();
DROP TRIGGER IF EXISTS staff_gaming_bans_guard ON hr.staff_gaming_bans;
DROP FUNCTION IF EXISTS hr.guard_staff_gaming_bans();");

            migrationBuilder.DropTable(
                name: "background_checks",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "candidate_stage_changes",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "discipline_records",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "performance_reviews",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "staff_blacklist",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "staff_gaming_bans",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "candidates",
                schema: "hr");
        }
    }
}
