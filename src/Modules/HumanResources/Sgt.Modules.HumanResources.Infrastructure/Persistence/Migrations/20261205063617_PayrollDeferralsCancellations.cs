using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PayrollDeferralsCancellations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payroll_deferrals",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installment_no = table.Column<int>(type: "integer", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_deferrals", x => new { x.tenant_id, x.run_id, x.kind, x.item_id });
                    table.CheckConstraint("ck_payroll_deferrals_values", "kind IN ('Advance','Deduction') AND reason IN ('NoContract','NegativeNet') AND amount > 0 AND installment_no >= 0 AND currency IN ('TRY','EUR','GBP','USD')");
                    table.ForeignKey(
                        name: "fk_payroll_deferrals_payroll_runs_tenant_id_run_id",
                        columns: x => new { x.tenant_id, x.run_id },
                        principalSchema: "hr",
                        principalTable: "payroll_runs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_item_cancellations",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    remaining = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_payroll_item_cancellations", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_payroll_item_cancellations_status", "status IN ('Pending','Approved','Rejected')");
                    table.CheckConstraint("ck_payroll_item_cancellations_values", "item_kind IN ('Advance','Deduction') AND remaining > 0 AND currency IN ('TRY','EUR','GBP','USD')");
                    table.ForeignKey(
                        name: "fk_payroll_item_cancellations_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_deferrals_tenant_id_employee_id",
                schema: "hr",
                table: "payroll_deferrals",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_item_cancellations_tenant_id_employee_id",
                schema: "hr",
                table: "payroll_item_cancellations",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_item_cancellations_tenant_id_requested_at_id",
                schema: "hr",
                table: "payroll_item_cancellations",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_payroll_item_cancellations_one_active",
                schema: "hr",
                table: "payroll_item_cancellations",
                columns: new[] { "tenant_id", "item_kind", "item_id" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            // Ertelenen kalemler koşuyla sabitlenir (append-only); iptal talebi dört gözlüdür: yalnız Pending -> Approved/Rejected, istek alanları değişmez,
            // karar veren isteyenden farklı, silme yok.
            migrationBuilder.Sql(@"
CREATE TRIGGER payroll_deferrals_append_only BEFORE UPDATE OR DELETE ON hr.payroll_deferrals FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_item_cancellations_no_delete BEFORE DELETE ON hr.payroll_item_cancellations FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE FUNCTION hr.guard_payroll_item_cancellations() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.item_kind, NEW.item_id, NEW.employee_id, NEW.currency, NEW.remaining)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.item_kind, OLD.item_id, OLD.employee_id, OLD.currency, OLD.remaining)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'payroll_item_cancellations: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payroll_item_cancellations_guard BEFORE UPDATE ON hr.payroll_item_cancellations
FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_item_cancellations();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hr.payroll_deferrals) OR EXISTS (SELECT 1 FROM hr.payroll_item_cancellations) THEN
        RAISE EXCEPTION 'Bordro erteleme/iptal kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS payroll_item_cancellations_guard ON hr.payroll_item_cancellations;
DROP FUNCTION IF EXISTS hr.guard_payroll_item_cancellations();");

            migrationBuilder.DropTable(
                name: "payroll_deferrals",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_item_cancellations",
                schema: "hr");
        }
    }
}
