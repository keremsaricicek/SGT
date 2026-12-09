using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeAnonymization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anonymized_at",
                schema: "hr",
                table: "employees",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "employee_anonymizations",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("pk_employee_anonymizations", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_employee_anonymizations_status", "status IN ('Pending','Approved','Rejected')");
                    table.ForeignKey(
                        name: "fk_employee_anonymizations_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_employee_anonymizations_tenant_id_employee_id_requested_at",
                schema: "hr",
                table: "employee_anonymizations",
                columns: new[] { "tenant_id", "employee_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ux_employee_anonymizations_one_active",
                schema: "hr",
                table: "employee_anonymizations",
                columns: new[] { "tenant_id", "employee_id" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            // Spec 054 / ADR-0010: işten çıkmış personel yalnız anonimleştirme komutuyla (anonymized_at dolarak, ANON-* değerlerle) değişir; geri alınamaz.
            // Talep dört gözlüdür (Pending -> Approved/Rejected; karar veren isteyenden farklı; silme yok).
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION hr.guard_employees() RETURNS trigger AS $$
BEGIN
    IF OLD.anonymized_at IS NOT NULL THEN
        RAISE EXCEPTION 'employees: anonimleştirilmiş personel değiştirilemez';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.sequence, NEW.number, NEW.hire_date, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.sequence, OLD.number, OLD.hire_date, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'employees: kimlik, numara ve işe başlama alanları değiştirilemez';
    END IF;
    IF NEW.anonymized_at IS NOT NULL THEN
        IF OLD.status <> 'Terminated' OR NEW.status <> 'Terminated' OR NEW.termination_date IS DISTINCT FROM OLD.termination_date
           OR NEW.linked_player_id IS DISTINCT FROM OLD.linked_player_id OR NEW.nationality IS DISTINCT FROM OLD.nationality OR NEW.document_type IS DISTINCT FROM OLD.document_type THEN
            RAISE EXCEPTION 'employees: anonimleştirme yalnız işten çıkmış personelde ve yalnız kişisel alanları değiştirir';
        END IF;
        IF NEW.first_name <> 'ANON' OR NEW.last_name NOT LIKE 'ANON-%' OR NEW.birth_date <> DATE '1900-01-01' OR NEW.phone_encrypted IS NOT NULL THEN
            RAISE EXCEPTION 'employees: anonim değerler ANON-* olmalı';
        END IF;
        RETURN NEW;
    END IF;
    IF OLD.status = 'Terminated' THEN
        RAISE EXCEPTION 'employees: işten çıkmış personel değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER employee_anonymizations_no_delete BEFORE DELETE ON hr.employee_anonymizations FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE FUNCTION hr.guard_employee_anonymizations() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.employee_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.employee_id)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'employee_anonymizations: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER employee_anonymizations_guard BEFORE UPDATE ON hr.employee_anonymizations FOR EACH ROW EXECUTE FUNCTION hr.guard_employee_anonymizations();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hr.employee_anonymizations) OR EXISTS (SELECT 1 FROM hr.employees WHERE anonymized_at IS NOT NULL) THEN
        RAISE EXCEPTION 'Anonimleştirme kaydı var; geri dönüş yapılamaz (anonim veri geri getirilemez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS employee_anonymizations_guard ON hr.employee_anonymizations;
DROP FUNCTION IF EXISTS hr.guard_employee_anonymizations();
DROP TRIGGER IF EXISTS employee_anonymizations_no_delete ON hr.employee_anonymizations;
CREATE OR REPLACE FUNCTION hr.guard_employees() RETURNS trigger AS $$
BEGIN
    IF OLD.status = 'Terminated' THEN
        RAISE EXCEPTION 'employees: işten çıkmış personel değiştirilemez';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.sequence, NEW.number, NEW.hire_date, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.sequence, OLD.number, OLD.hire_date, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'employees: kimlik, numara ve işe başlama alanları değiştirilemez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;");

            migrationBuilder.DropTable(
                name: "employee_anonymizations",
                schema: "hr");

            migrationBuilder.DropColumn(
                name: "anonymized_at",
                schema: "hr",
                table: "employees");
        }
    }
}
