using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Payroll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "advances",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    installments = table.Column<int>(type: "integer", nullable: false),
                    first_year = table.Column<int>(type: "integer", nullable: false),
                    first_month = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_advances", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_advances_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deductions",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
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
                    table.PrimaryKey("pk_deductions", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_deductions_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_rates",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    overtime_multiplier = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    income_tax_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    employee_social_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    employer_social_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    monthly_hours_divisor = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    tronc_taxable = table.Column<bool>(type: "boolean", nullable: false),
                    max_advance_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_payroll_rates", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "tronc_pools",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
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
                    table.PrimaryKey("pk_tronc_pools", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "payroll_runs",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    rates_id = table.Column<Guid>(type: "uuid", nullable: false),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paid_by = table.Column<Guid>(type: "uuid", nullable: true),
                    paid_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    paid_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    paid_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_payroll_runs", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_payroll_runs_payroll_rates_tenant_id_rates_id",
                        columns: x => new { x.tenant_id, x.rates_id },
                        principalSchema: "hr",
                        principalTable: "payroll_rates",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tronc_shares",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pool_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    weight = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tronc_shares", x => new { x.tenant_id, x.pool_id, x.employee_id });
                    table.ForeignKey(
                        name: "fk_tronc_shares_employees_tenant_id_employee_id",
                        columns: x => new { x.tenant_id, x.employee_id },
                        principalSchema: "hr",
                        principalTable: "employees",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tronc_shares_tronc_pools_tenant_id_pool_id",
                        columns: x => new { x.tenant_id, x.pool_id },
                        principalSchema: "hr",
                        principalTable: "tronc_pools",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_advance_recoveries",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installment_no = table.Column<int>(type: "integer", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_advance_recoveries", x => new { x.tenant_id, x.advance_id, x.installment_no });
                    table.ForeignKey(
                        name: "fk_payroll_advance_recoveries_advances_tenant_id_advance_id",
                        columns: x => new { x.tenant_id, x.advance_id },
                        principalSchema: "hr",
                        principalTable: "advances",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payroll_advance_recoveries_payroll_runs_tenant_id_run_id",
                        columns: x => new { x.tenant_id, x.run_id },
                        principalSchema: "hr",
                        principalTable: "payroll_runs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_deduction_links",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deduction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_deduction_links", x => new { x.tenant_id, x.deduction_id });
                    table.ForeignKey(
                        name: "fk_payroll_deduction_links_deductions_tenant_id_deduction_id",
                        columns: x => new { x.tenant_id, x.deduction_id },
                        principalSchema: "hr",
                        principalTable: "deductions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payroll_deduction_links_payroll_runs_tenant_id_run_id",
                        columns: x => new { x.tenant_id, x.run_id },
                        principalSchema: "hr",
                        principalTable: "payroll_runs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_lines",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    overtime_minutes = table.Column<int>(type: "integer", nullable: false),
                    overtime_pay = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tronc_pay = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    advance_deduction = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    other_deduction = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    income_tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    employee_social = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    employer_social = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_lines", x => new { x.tenant_id, x.run_id, x.line_no });
                    table.ForeignKey(
                        name: "fk_payroll_lines_payroll_runs_tenant_id_run_id",
                        columns: x => new { x.tenant_id, x.run_id },
                        principalSchema: "hr",
                        principalTable: "payroll_runs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_overtime_links",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    overtime_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_overtime_links", x => new { x.tenant_id, x.overtime_id });
                    table.ForeignKey(
                        name: "fk_payroll_overtime_links_overtime_requests_tenant_id_overtime",
                        columns: x => new { x.tenant_id, x.overtime_id },
                        principalSchema: "hr",
                        principalTable: "overtime_requests",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payroll_overtime_links_payroll_runs_tenant_id_run_id",
                        columns: x => new { x.tenant_id, x.run_id },
                        principalSchema: "hr",
                        principalTable: "payroll_runs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_tronc_links",
                schema: "hr",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pool_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payroll_tronc_links", x => new { x.tenant_id, x.pool_id });
                    table.ForeignKey(
                        name: "fk_payroll_tronc_links_payroll_runs_tenant_id_run_id",
                        columns: x => new { x.tenant_id, x.run_id },
                        principalSchema: "hr",
                        principalTable: "payroll_runs",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payroll_tronc_links_tronc_pools_tenant_id_pool_id",
                        columns: x => new { x.tenant_id, x.pool_id },
                        principalSchema: "hr",
                        principalTable: "tronc_pools",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_advances_tenant_id_employee_id",
                schema: "hr",
                table: "advances",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_advances_tenant_id_requested_at_id",
                schema: "hr",
                table: "advances",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_deductions_tenant_id_employee_id",
                schema: "hr",
                table: "deductions",
                columns: new[] { "tenant_id", "employee_id" });

            migrationBuilder.CreateIndex(
                name: "ix_deductions_tenant_id_requested_at_id",
                schema: "hr",
                table: "deductions",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_advance_recoveries_tenant_id_run_id",
                schema: "hr",
                table: "payroll_advance_recoveries",
                columns: new[] { "tenant_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_deduction_links_tenant_id_run_id",
                schema: "hr",
                table: "payroll_deduction_links",
                columns: new[] { "tenant_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_overtime_links_tenant_id_run_id",
                schema: "hr",
                table: "payroll_overtime_links",
                columns: new[] { "tenant_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_rates_tenant_id_requested_at_id",
                schema: "hr",
                table: "payroll_rates",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_payroll_rates_one_pending",
                schema: "hr",
                table: "payroll_rates",
                column: "tenant_id",
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_payroll_runs_tenant_id_rates_id",
                schema: "hr",
                table: "payroll_runs",
                columns: new[] { "tenant_id", "rates_id" });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_runs_tenant_id_requested_at_id",
                schema: "hr",
                table: "payroll_runs",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_payroll_runs_one_active_period",
                schema: "hr",
                table: "payroll_runs",
                columns: new[] { "tenant_id", "year", "month" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_payroll_tronc_links_tenant_id_run_id",
                schema: "hr",
                table: "payroll_tronc_links",
                columns: new[] { "tenant_id", "run_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tronc_pools_tenant_id_requested_at_id",
                schema: "hr",
                table: "tronc_pools",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_tronc_shares_tenant_id_employee_id",
                schema: "hr",
                table: "tronc_shares",
                columns: new[] { "tenant_id", "employee_id" });
            // Kısıtlar ve tetikleyiciler (Spec 039, PARA KODU): CHECK, append-only, dört göz, bordro bağlantıları.
            migrationBuilder.Sql(@"
ALTER TABLE hr.payroll_rates
    ADD CONSTRAINT ck_payroll_rates_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_payroll_rates_ranges CHECK (overtime_multiplier BETWEEN 1 AND 5 AND income_tax_percent BETWEEN 0 AND 100 AND employee_social_percent BETWEEN 0 AND 100
        AND employer_social_percent BETWEEN 0 AND 100 AND monthly_hours_divisor BETWEEN 1 AND 744 AND max_advance_percent BETWEEN 0 AND 100);
ALTER TABLE hr.advances
    ADD CONSTRAINT ck_advances_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_advances_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_advances_amount CHECK (amount > 0 AND amount <= 99999999),
    ADD CONSTRAINT ck_advances_installments CHECK (installments BETWEEN 1 AND 24 AND first_month BETWEEN 1 AND 12 AND first_year BETWEEN 2000 AND 2100);
ALTER TABLE hr.deductions
    ADD CONSTRAINT ck_deductions_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_deductions_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_deductions_amount CHECK (amount > 0 AND amount <= 99999999),
    ADD CONSTRAINT ck_deductions_period CHECK (month BETWEEN 1 AND 12 AND year BETWEEN 2000 AND 2100 AND length(label) > 0);
ALTER TABLE hr.tronc_pools
    ADD CONSTRAINT ck_tronc_pools_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_tronc_pools_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_tronc_pools_total CHECK (total > 0 AND total <= 99999999);
ALTER TABLE hr.tronc_shares
    ADD CONSTRAINT ck_tronc_shares_values CHECK (weight > 0 AND amount >= 0);
ALTER TABLE hr.payroll_runs
    ADD CONSTRAINT ck_payroll_runs_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_payroll_runs_period CHECK (month BETWEEN 1 AND 12 AND year BETWEEN 2000 AND 2100),
    ADD CONSTRAINT ck_payroll_runs_paid CHECK ((paid_at IS NULL AND paid_by IS NULL) OR (paid_at IS NOT NULL AND paid_by IS NOT NULL AND status = 'Approved'));
ALTER TABLE hr.payroll_lines
    ADD CONSTRAINT ck_payroll_lines_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_payroll_lines_nonneg CHECK (gross >= 0 AND overtime_minutes >= 0 AND overtime_pay >= 0 AND tronc_pay >= 0 AND advance_deduction >= 0 AND other_deduction >= 0
        AND income_tax >= 0 AND employee_social >= 0 AND employer_social >= 0 AND net >= 0),
    ADD CONSTRAINT ck_payroll_lines_net CHECK (net = gross + overtime_pay + tronc_pay - advance_deduction - other_deduction - income_tax - employee_social);
ALTER TABLE hr.payroll_advance_recoveries
    ADD CONSTRAINT ck_payroll_recoveries_values CHECK (installment_no >= 1 AND amount >= 0);

-- Değer kayıtları append-only (düzeltme yeni kayıtla).
CREATE TRIGGER payroll_rates_no_delete BEFORE DELETE ON hr.payroll_rates FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER advances_no_delete BEFORE DELETE ON hr.advances FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER deductions_no_delete BEFORE DELETE ON hr.deductions FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER tronc_pools_no_delete BEFORE DELETE ON hr.tronc_pools FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_runs_no_delete BEFORE DELETE ON hr.payroll_runs FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER tronc_shares_append_only BEFORE UPDATE OR DELETE ON hr.tronc_shares FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_lines_append_only BEFORE UPDATE OR DELETE ON hr.payroll_lines FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_advance_recoveries_no_update BEFORE UPDATE ON hr.payroll_advance_recoveries FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_deduction_links_no_update BEFORE UPDATE ON hr.payroll_deduction_links FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_tronc_links_no_update BEFORE UPDATE ON hr.payroll_tronc_links FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();
CREATE TRIGGER payroll_overtime_links_no_update BEFORE UPDATE ON hr.payroll_overtime_links FOR EACH ROW EXECUTE FUNCTION hr.forbid_change();

-- Karar tabloları: yalnız Pending -> Approved/Rejected; istek alanları değişmez; karar veren isteyenden farklı.
CREATE FUNCTION hr.guard_payroll_rates() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.overtime_multiplier, NEW.income_tax_percent, NEW.employee_social_percent, NEW.employer_social_percent, NEW.monthly_hours_divisor, NEW.tronc_taxable, NEW.max_advance_percent) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.overtime_multiplier, OLD.income_tax_percent, OLD.employee_social_percent, OLD.employer_social_percent, OLD.monthly_hours_divisor, OLD.tronc_taxable, OLD.max_advance_percent)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'payroll_rates: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payroll_rates_guard BEFORE UPDATE ON hr.payroll_rates
FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_rates();

CREATE FUNCTION hr.guard_advances() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.employee_id, NEW.currency, NEW.amount, NEW.installments, NEW.first_year, NEW.first_month) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.employee_id, OLD.currency, OLD.amount, OLD.installments, OLD.first_year, OLD.first_month)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'advances: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER advances_guard BEFORE UPDATE ON hr.advances
FOR EACH ROW EXECUTE FUNCTION hr.guard_advances();

CREATE FUNCTION hr.guard_deductions() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.employee_id, NEW.currency, NEW.amount, NEW.year, NEW.month, NEW.label) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.employee_id, OLD.currency, OLD.amount, OLD.year, OLD.month, OLD.label)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'deductions: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER deductions_guard BEFORE UPDATE ON hr.deductions
FOR EACH ROW EXECUTE FUNCTION hr.guard_deductions();

CREATE FUNCTION hr.guard_tronc_pools() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.business_date, NEW.currency, NEW.total) IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.business_date, OLD.currency, OLD.total)
       OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id THEN
        RAISE EXCEPTION 'tronc_pools: karar sonrası değişiklik veya aynı kişinin onayı yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER tronc_pools_guard BEFORE UPDATE ON hr.tronc_pools
FOR EACH ROW EXECUTE FUNCTION hr.guard_tronc_pools();

-- Bordro koşusu: Pending -> Approved/Rejected (dört göz); Approved -> ödenmiş (tek sefer, yalnız paid_* alanları).
CREATE FUNCTION hr.guard_payroll_runs() RETURNS trigger AS $$
BEGIN
    IF ROW(NEW.tenant_id, NEW.id, NEW.year, NEW.month, NEW.rates_id, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.year, OLD.month, OLD.rates_id, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'payroll_runs: istek alanları değiştirilemez';
    END IF;
    IF OLD.status = 'Pending' THEN
        IF NEW.status NOT IN ('Approved','Rejected') OR NEW.decided_by IS NULL OR NEW.decided_by = OLD.actor_id OR NEW.paid_at IS NOT NULL THEN
            RAISE EXCEPTION 'payroll_runs: geçersiz karar (aynı kişinin onayı veya ödeme yasak)';
        END IF;
    ELSIF OLD.status = 'Approved' AND OLD.paid_at IS NULL THEN
        IF NEW.paid_at IS NULL OR NEW.status <> 'Approved'
           OR ROW(NEW.decided_by, NEW.decided_at, NEW.decision_terminal, NEW.decision_reason_code, NEW.decision_correlation_id)
              IS DISTINCT FROM ROW(OLD.decided_by, OLD.decided_at, OLD.decision_terminal, OLD.decision_reason_code, OLD.decision_correlation_id) THEN
            RAISE EXCEPTION 'payroll_runs: onaylı koşuda yalnız ödeme yazılabilir';
        END IF;
    ELSE
        RAISE EXCEPTION 'payroll_runs: karar/ödeme sonrası değişiklik yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payroll_runs_guard BEFORE UPDATE ON hr.payroll_runs
FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_runs();

-- Bağlantılar yalnız koşu Rejected iken silinebilir; ret anında veritabanı serbest bırakır (kalem bir sonraki bordroya girebilir).
CREATE FUNCTION hr.guard_payroll_link_delete() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM hr.payroll_runs WHERE tenant_id = OLD.tenant_id AND id = OLD.run_id AND status = 'Rejected') THEN
        RAISE EXCEPTION 'bordro bağlantısı yalnız reddedilmiş koşudan silinebilir';
    END IF;
    RETURN OLD;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payroll_advance_recoveries_delete_guard BEFORE DELETE ON hr.payroll_advance_recoveries FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_link_delete();
CREATE TRIGGER payroll_deduction_links_delete_guard BEFORE DELETE ON hr.payroll_deduction_links FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_link_delete();
CREATE TRIGGER payroll_tronc_links_delete_guard BEFORE DELETE ON hr.payroll_tronc_links FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_link_delete();
CREATE TRIGGER payroll_overtime_links_delete_guard BEFORE DELETE ON hr.payroll_overtime_links FOR EACH ROW EXECUTE FUNCTION hr.guard_payroll_link_delete();

CREATE FUNCTION hr.release_payroll_links() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'Rejected' AND OLD.status <> 'Rejected' THEN
        DELETE FROM hr.payroll_advance_recoveries WHERE tenant_id = NEW.tenant_id AND run_id = NEW.id;
        DELETE FROM hr.payroll_deduction_links WHERE tenant_id = NEW.tenant_id AND run_id = NEW.id;
        DELETE FROM hr.payroll_tronc_links WHERE tenant_id = NEW.tenant_id AND run_id = NEW.id;
        DELETE FROM hr.payroll_overtime_links WHERE tenant_id = NEW.tenant_id AND run_id = NEW.id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER payroll_runs_release AFTER UPDATE ON hr.payroll_runs
FOR EACH ROW EXECUTE FUNCTION hr.release_payroll_links();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Ücret kaydı (denetim kanıtı) varken geri dönülmez; kayıtlar silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM hr.payroll_rates) OR EXISTS (SELECT 1 FROM hr.advances) OR EXISTS (SELECT 1 FROM hr.deductions)
       OR EXISTS (SELECT 1 FROM hr.tronc_pools) OR EXISTS (SELECT 1 FROM hr.payroll_runs) THEN
        RAISE EXCEPTION 'İK ücret kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS payroll_runs_release ON hr.payroll_runs;
DROP FUNCTION IF EXISTS hr.release_payroll_links();
DROP TRIGGER IF EXISTS payroll_runs_guard ON hr.payroll_runs;
DROP FUNCTION IF EXISTS hr.guard_payroll_runs();
DROP FUNCTION IF EXISTS hr.guard_payroll_link_delete() CASCADE;
DROP TRIGGER IF EXISTS payroll_rates_guard ON hr.payroll_rates;
DROP FUNCTION IF EXISTS hr.guard_payroll_rates();
DROP TRIGGER IF EXISTS advances_guard ON hr.advances;
DROP FUNCTION IF EXISTS hr.guard_advances();
DROP TRIGGER IF EXISTS deductions_guard ON hr.deductions;
DROP FUNCTION IF EXISTS hr.guard_deductions();
DROP TRIGGER IF EXISTS tronc_pools_guard ON hr.tronc_pools;
DROP FUNCTION IF EXISTS hr.guard_tronc_pools();");

            migrationBuilder.DropTable(
                name: "payroll_advance_recoveries",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_deduction_links",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_lines",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_overtime_links",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_tronc_links",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "tronc_shares",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "advances",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "deductions",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_runs",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "tronc_pools",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "payroll_rates",
                schema: "hr");
        }
    }
}
