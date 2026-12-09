using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Workforce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attendance_records",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<long>(type: "bigint", nullable: false),
                    direction = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attendance_records", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_attendance_records_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "leave_requests",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leave_requests", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_leave_requests_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "overtime_requests",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_date = table.Column<DateOnly>(type: "date", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_overtime_requests", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_overtime_requests_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "shifts",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    area = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shifts", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_shifts_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "staff_cards",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    card_encrypted = table.Column<string>(type: "text", nullable: false),
                    card_blind_index = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_cards", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_staff_cards_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attendance_records_tenant_id_at_id",
                schema: "hr",
                table: "attendance_records",
                columns: new[] { "tenant_id", "at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_attendance_records_tenant_id_employee_id_seq",
                schema: "hr",
                table: "attendance_records",
                columns: new[] { "tenant_id", "employee_id", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_leave_requests_tenant_id_employee_id_start_date",
                schema: "hr",
                table: "leave_requests",
                columns: new[] { "tenant_id", "employee_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "ix_leave_requests_tenant_id_requested_at_id",
                schema: "hr",
                table: "leave_requests",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_overtime_requests_tenant_id_requested_at_id",
                schema: "hr",
                table: "overtime_requests",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_overtime_one_active_per_day",
                schema: "hr",
                table: "overtime_requests",
                columns: new[] { "tenant_id", "employee_id", "work_date" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_shifts_tenant_id_employee_id_starts_at",
                schema: "hr",
                table: "shifts",
                columns: new[] { "tenant_id", "employee_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_shifts_tenant_id_starts_at_id",
                schema: "hr",
                table: "shifts",
                columns: new[] { "tenant_id", "starts_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_staff_cards_active_card",
                schema: "hr",
                table: "staff_cards",
                columns: new[] { "tenant_id", "card_blind_index" },
                unique: true,
                filter: "is_active");

            migrationBuilder.CreateIndex(
                name: "ux_staff_cards_one_active",
                schema: "hr",
                table: "staff_cards",
                columns: new[] { "tenant_id", "employee_id" },
                unique: true,
                filter: "is_active");

            // Kısıtlar ve tetikleyiciler (Spec 038): CHECK listeleri, append-only devam kaydı, karar ve durum korumaları.
            migrationBuilder.Sql(@"
ALTER TABLE hr.shifts
    ADD CONSTRAINT ck_shifts_status CHECK (status IN ('Planned','Cancelled')),
    ADD CONSTRAINT ck_shifts_period CHECK (ends_at > starts_at AND ends_at - starts_at <= interval '16 hours');
ALTER TABLE hr.attendance_records
    ADD CONSTRAINT ck_attendance_direction CHECK (direction IN ('In','Out')),
    ADD CONSTRAINT ck_attendance_source CHECK (source IN ('Card','Manual')),
    ADD CONSTRAINT ck_attendance_seq CHECK (seq > 0 AND ((seq % 2 = 1) = (direction = 'In')));
ALTER TABLE hr.leave_requests
    ADD CONSTRAINT ck_leave_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_leave_kind CHECK (kind IN ('Annual','Sick','Unpaid','Other')),
    ADD CONSTRAINT ck_leave_period CHECK (end_date >= start_date);
ALTER TABLE hr.overtime_requests
    ADD CONSTRAINT ck_overtime_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_overtime_minutes CHECK (minutes BETWEEN 1 AND 720);

CREATE TRIGGER attendance_records_append_only BEFORE UPDATE OR DELETE ON hr.attendance_records
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER shifts_no_delete BEFORE DELETE ON hr.shifts
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER staff_cards_no_delete BEFORE DELETE ON hr.staff_cards
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER leave_requests_no_delete BEFORE DELETE ON hr.leave_requests
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER overtime_requests_no_delete BEFORE DELETE ON hr.overtime_requests
FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();

-- Vardiya: yalnız Planned -> Cancelled. Kart: yalnız aktif -> pasif.
CREATE FUNCTION hr.guard_shifts() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Planned' OR NEW.status <> 'Cancelled'
       OR ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.starts_at, NEW.ends_at, NEW.area, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.starts_at, OLD.ends_at, OLD.area, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'shifts: yalnız Planned -> Cancelled geçişi yapılabilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER shifts_guard BEFORE UPDATE ON hr.shifts
FOR EACH ROW EXECUTE FUNCTION hr.guard_shifts();

CREATE FUNCTION hr.guard_staff_cards() RETURNS trigger AS $$
BEGIN
    IF NOT OLD.is_active OR NEW.is_active
       OR ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.card_encrypted, NEW.card_blind_index, NEW.issued_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.card_encrypted, OLD.card_blind_index, OLD.issued_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'staff_cards: yalnız aktif -> pasif geçişi yapılabilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER staff_cards_guard BEFORE UPDATE ON hr.staff_cards
FOR EACH ROW EXECUTE FUNCTION hr.guard_staff_cards();

-- Karar tabloları: yalnız Pending -> Approved/Rejected; istek alanları değişmez.
CREATE FUNCTION hr.guard_leave_requests() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.kind, NEW.start_date, NEW.end_date, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.kind, OLD.start_date, OLD.end_date, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'leave_requests: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER leave_requests_guard BEFORE UPDATE ON hr.leave_requests
FOR EACH ROW EXECUTE FUNCTION hr.guard_leave_requests();

CREATE FUNCTION hr.guard_overtime_requests() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.employee_id, NEW.work_date, NEW.minutes, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.employee_id, OLD.work_date, OLD.minutes, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'overtime_requests: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER overtime_requests_guard BEFORE UPDATE ON hr.overtime_requests
FOR EACH ROW EXECUTE FUNCTION hr.guard_overtime_requests();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Devam kaydı (denetim kanıtı) varken geri dönülmez; kayıtlar silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hr.attendance_records) OR EXISTS (SELECT 1 FROM hr.leave_requests) OR EXISTS (SELECT 1 FROM hr.overtime_requests) THEN
        RAISE EXCEPTION 'İK devam/izin/mesai kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS overtime_requests_guard ON hr.overtime_requests;
DROP FUNCTION IF EXISTS hr.guard_overtime_requests();
DROP TRIGGER IF EXISTS leave_requests_guard ON hr.leave_requests;
DROP FUNCTION IF EXISTS hr.guard_leave_requests();
DROP TRIGGER IF EXISTS staff_cards_guard ON hr.staff_cards;
DROP FUNCTION IF EXISTS hr.guard_staff_cards();
DROP TRIGGER IF EXISTS shifts_guard ON hr.shifts;
DROP FUNCTION IF EXISTS hr.guard_shifts();
DROP TRIGGER IF EXISTS overtime_requests_no_delete ON hr.overtime_requests;
DROP TRIGGER IF EXISTS leave_requests_no_delete ON hr.leave_requests;
DROP TRIGGER IF EXISTS staff_cards_no_delete ON hr.staff_cards;
DROP TRIGGER IF EXISTS shifts_no_delete ON hr.shifts;
DROP TRIGGER IF EXISTS attendance_records_append_only ON hr.attendance_records;");

            migrationBuilder.DropTable(
                name: "attendance_records",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "leave_requests",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "overtime_requests",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "shifts",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "staff_cards",
                schema: "hr");
        }
    }
}
