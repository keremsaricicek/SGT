using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Audit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Incidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "incidents",
                schema: "audit",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    severity = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    location = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    camera_ref = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    player_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    open_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    open_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    open_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolution = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    close_status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    close_requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                    close_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    close_request_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    close_request_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    close_request_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    close_decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    close_decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    close_decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    close_decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    close_decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    touch = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidents", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_incidents_category", "category IN ('Cheating','Theft','Dispute','Safety','Procedure','Other')");
                    table.CheckConstraint("ck_incidents_close_status", "close_status IS NULL OR close_status IN ('Pending','Approved','Rejected')");
                    table.CheckConstraint("ck_incidents_severity", "severity IN ('Low','Medium','High')");
                    table.CheckConstraint("ck_incidents_status", "status IN ('Open','ClosePending','Closed')");
                });

            migrationBuilder.CreateTable(
                name: "incident_events",
                schema: "audit",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incident_events", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_incident_events_incidents_tenant_id_incident_id",
                        columns: x => new { x.tenant_id, x.incident_id },
                        principalSchema: "audit",
                        principalTable: "incidents",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incident_notes",
                schema: "audit",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incident_notes", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_incident_notes_incidents_tenant_id_incident_id",
                        columns: x => new { x.tenant_id, x.incident_id },
                        principalSchema: "audit",
                        principalTable: "incidents",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_incident_events_tenant_id_incident_id_at",
                schema: "audit",
                table: "incident_events",
                columns: new[] { "tenant_id", "incident_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_incident_notes_tenant_id_incident_id_at",
                schema: "audit",
                table: "incident_notes",
                columns: new[] { "tenant_id", "incident_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_tenant_id_opened_at_id",
                schema: "audit",
                table: "incidents",
                columns: new[] { "tenant_id", "opened_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_tenant_id_status_opened_at",
                schema: "audit",
                table: "incidents",
                columns: new[] { "tenant_id", "status", "opened_at" });

            // Kanıt notları ve olay zaman çizelgesi append-only; olay silinemez, kapanan olay değiştirilemez (Spec 082).
            migrationBuilder.Sql(@"
CREATE FUNCTION audit.reject_incident_child_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% append-only: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER incident_notes_append_only BEFORE UPDATE OR DELETE ON audit.incident_notes
FOR EACH ROW EXECUTE FUNCTION audit.reject_incident_child_mutation();
CREATE TRIGGER incident_events_append_only BEFORE UPDATE OR DELETE ON audit.incident_events
FOR EACH ROW EXECUTE FUNCTION audit.reject_incident_child_mutation();

CREATE FUNCTION audit.guard_incident_mutation() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'audit.incidents silinemez';
    END IF;
    IF OLD.status = 'Closed' THEN
        RAISE EXCEPTION 'audit.incidents: kapanan olay değiştirilemez';
    END IF;
    IF NEW.id <> OLD.id OR NEW.tenant_id <> OLD.tenant_id OR NEW.title <> OLD.title OR NEW.category <> OLD.category OR NEW.severity <> OLD.severity
       OR NEW.location <> OLD.location OR NEW.description <> OLD.description OR NEW.occurred_at <> OLD.occurred_at OR NEW.opened_by <> OLD.opened_by OR NEW.opened_at <> OLD.opened_at THEN
        RAISE EXCEPTION 'audit.incidents: açılış alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER incidents_guard BEFORE UPDATE OR DELETE ON audit.incidents
FOR EACH ROW EXECUTE FUNCTION audit.guard_incident_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS incidents_guard ON audit.incidents;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS incident_events_append_only ON audit.incident_events;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS incident_notes_append_only ON audit.incident_notes;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS audit.guard_incident_mutation();");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS audit.reject_incident_child_mutation();");

            migrationBuilder.DropTable(
                name: "incident_events",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "incident_notes",
                schema: "audit");

            migrationBuilder.DropTable(
                name: "incidents",
                schema: "audit");
        }
    }
}
