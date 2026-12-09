using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Accounting.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialAccounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "accounting");

            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_accounts", x => new { x.tenant_id, x.code });
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "accounting",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.event_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "journal_counters",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_number = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_journal_counters", x => x.tenant_id);
                });

            migrationBuilder.CreateTable(
                name: "journals",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    entry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    source_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_seq = table.Column<int>(type: "integer", nullable: false),
                    reverses_journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_journals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "mapping_proposals",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    debit_account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    credit_account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tax_rate_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    tax_account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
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
                    table.PrimaryKey("pk_mapping_proposals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    dead_lettered = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "period_locks",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_locks", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "journal_lines",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_no = table.Column<int>(type: "integer", nullable: false),
                    account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    rate_try = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    try_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    memo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_journal_lines", x => new { x.tenant_id, x.journal_id, x.line_no });
                    table.ForeignKey(
                        name: "fk_journal_lines_accounts_tenant_id_account_code",
                        columns: x => new { x.tenant_id, x.account_code },
                        principalSchema: "accounting",
                        principalTable: "accounts",
                        principalColumns: new[] { "tenant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_journal_lines_journals_tenant_id_journal_id",
                        columns: x => new { x.tenant_id, x.journal_id },
                        principalSchema: "accounting",
                        principalTable: "journals",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reversal_requests",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reversal_journal_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("pk_reversal_requests", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_reversal_requests_journals_tenant_id_journal_id",
                        columns: x => new { x.tenant_id, x.journal_id },
                        principalSchema: "accounting",
                        principalTable: "journals",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reversal_requests_journals_tenant_id_reversal_journal_id",
                        columns: x => new { x.tenant_id, x.reversal_journal_id },
                        principalSchema: "accounting",
                        principalTable: "journals",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "suspense_items",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    source_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolve_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    resolve_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    resolve_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suspense_items", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_suspense_items_journals_tenant_id_journal_id",
                        columns: x => new { x.tenant_id, x.journal_id },
                        principalSchema: "accounting",
                        principalTable: "journals",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_balances",
                schema: "accounting",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    account_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    try_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_balances", x => new { x.tenant_id, x.year, x.month, x.account_code, x.currency });
                });

            migrationBuilder.CreateIndex(
                name: "ix_journal_lines_tenant_id_account_code_currency",
                schema: "accounting",
                table: "journal_lines",
                columns: new[] { "tenant_id", "account_code", "currency" })
                .Annotation("Npgsql:IndexInclude", new[] { "amount", "try_amount" });

            migrationBuilder.CreateIndex(
                name: "ix_journals_tenant_id_entry_date",
                schema: "accounting",
                table: "journals",
                columns: new[] { "tenant_id", "entry_date" });

            migrationBuilder.CreateIndex(
                name: "ix_journals_tenant_id_number",
                schema: "accounting",
                table: "journals",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_journals_one_reversal",
                schema: "accounting",
                table: "journals",
                columns: new[] { "tenant_id", "reverses_journal_id" },
                unique: true,
                filter: "reverses_journal_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_journals_source_once",
                schema: "accounting",
                table: "journals",
                columns: new[] { "tenant_id", "source_event_id", "source_seq" },
                unique: true,
                filter: "source_event_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_mapping_proposals_tenant_id_requested_at_id",
                schema: "accounting",
                table: "mapping_proposals",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_mapping_proposals_tenant_id_source_key_decided_at",
                schema: "accounting",
                table: "mapping_proposals",
                columns: new[] { "tenant_id", "source_key", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "ux_mapping_proposals_one_pending",
                schema: "accounting",
                table: "mapping_proposals",
                columns: new[] { "tenant_id", "source_key" },
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_next_attempt_at",
                schema: "accounting",
                table: "outbox_messages",
                column: "next_attempt_at",
                filter: "processed_at IS NULL AND dead_lettered = false");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_tenant_id_dead_lettered",
                schema: "accounting",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dead_lettered" });

            migrationBuilder.CreateIndex(
                name: "ix_period_locks_tenant_id_year_month",
                schema: "accounting",
                table: "period_locks",
                columns: new[] { "tenant_id", "year", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reversal_requests_tenant_id_requested_at_id",
                schema: "accounting",
                table: "reversal_requests",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_reversal_requests_tenant_id_reversal_journal_id",
                schema: "accounting",
                table: "reversal_requests",
                columns: new[] { "tenant_id", "reversal_journal_id" });

            migrationBuilder.CreateIndex(
                name: "ux_reversal_requests_one_active",
                schema: "accounting",
                table: "reversal_requests",
                columns: new[] { "tenant_id", "journal_id" },
                unique: true,
                filter: "status IN ('Pending','Approved')");

            migrationBuilder.CreateIndex(
                name: "ix_suspense_items_tenant_id_journal_id",
                schema: "accounting",
                table: "suspense_items",
                columns: new[] { "tenant_id", "journal_id" });

            migrationBuilder.CreateIndex(
                name: "ix_suspense_items_tenant_id_status_recorded_at_id",
                schema: "accounting",
                table: "suspense_items",
                columns: new[] { "tenant_id", "status", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_suspense_items_source_once",
                schema: "accounting",
                table: "suspense_items",
                columns: new[] { "tenant_id", "source_event_id", "seq" },
                unique: true);

            // Kısıtlar ve tetikleyiciler (Spec 034-036): CHECK listeleri, append-only defter, denge, dönem kilidi, ters kayıt ve karar koruması.
            migrationBuilder.Sql(@"
ALTER TABLE accounting.accounts
    ADD CONSTRAINT ck_accounts_code CHECK (code ~ '^[0-9]+(\.[0-9]+)*$'),
    ADD CONSTRAINT ck_accounts_kind CHECK (kind IN ('Asset','Liability','Equity','Income','Expense'));

ALTER TABLE accounting.journals
    ADD CONSTRAINT ck_journals_number CHECK (number > 0),
    ADD CONSTRAINT ck_journals_source CHECK (source IN ('Manual','Auto','Reversal')),
    ADD CONSTRAINT ck_journals_reversal CHECK ((source = 'Reversal') = (reverses_journal_id IS NOT NULL)),
    ADD CONSTRAINT ck_journals_auto CHECK ((source = 'Auto') = (source_event_id IS NOT NULL AND source_key IS NOT NULL)),
    ADD CONSTRAINT fk_journals_reverses FOREIGN KEY (tenant_id, reverses_journal_id) REFERENCES accounting.journals (tenant_id, id);

ALTER TABLE accounting.journal_lines
    ADD CONSTRAINT ck_journal_lines_no CHECK (line_no > 0),
    ADD CONSTRAINT ck_journal_lines_amount CHECK (amount <> 0 AND amount = round(amount, 2)),
    ADD CONSTRAINT ck_journal_lines_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_journal_lines_rate CHECK (rate_try > 0),
    ADD CONSTRAINT ck_journal_lines_try CHECK (try_amount = round(try_amount, 2) AND ((amount > 0 AND try_amount >= 0) OR (amount < 0 AND try_amount <= 0)));

ALTER TABLE accounting.reversal_requests
    ADD CONSTRAINT ck_reversal_requests_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_reversal_requests_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL AND reversal_journal_id IS NULL)
        OR (status = 'Approved' AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> actor_id AND decision_terminal IS NOT NULL
            AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL AND reversal_journal_id IS NOT NULL)
        OR (status = 'Rejected' AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> actor_id AND decision_terminal IS NOT NULL
            AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL AND reversal_journal_id IS NULL));

ALTER TABLE accounting.mapping_proposals
    ADD CONSTRAINT ck_mapping_proposals_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_mapping_proposals_accounts CHECK (debit_account <> credit_account),
    ADD CONSTRAINT ck_mapping_proposals_tax CHECK ((tax_rate_percent IS NULL OR (tax_rate_percent >= 0 AND tax_rate_percent <= 100)) AND (COALESCE(tax_rate_percent, 0) > 0) = (tax_account IS NOT NULL)),
    ADD CONSTRAINT ck_mapping_proposals_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL AND decision_terminal IS NULL AND decision_reason_code IS NULL AND decision_correlation_id IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> actor_id AND decision_terminal IS NOT NULL
            AND decision_reason_code IS NOT NULL AND decision_correlation_id IS NOT NULL));

ALTER TABLE accounting.suspense_items
    ADD CONSTRAINT ck_suspense_items_status CHECK (status IN ('Open','Resolved')),
    ADD CONSTRAINT ck_suspense_items_reason CHECK (reason IN ('Unmapped','AccountInvalid','RateMissing','PeriodClosed','InvalidAmount','UnsupportedCurrency','IdConflict')),
    -- Askı satırı desteklenmeyen para birimini de taşıyabilir (olay kaybolmaz): 3 harfli ISO kodu, bozuk değer 'XXX'.
    ADD CONSTRAINT ck_suspense_items_currency CHECK (currency ~ '^[A-Z]{3}$'),
    ADD CONSTRAINT ck_suspense_items_amount CHECK (amount <> 0),
    ADD CONSTRAINT ck_suspense_items_resolution CHECK (
        (status = 'Open' AND journal_id IS NULL AND resolved_at IS NULL AND resolved_by IS NULL)
        OR (status = 'Resolved' AND journal_id IS NOT NULL AND resolved_at IS NOT NULL AND resolved_by IS NOT NULL AND resolve_terminal IS NOT NULL
            AND resolve_reason_code IS NOT NULL AND resolve_correlation_id IS NOT NULL));

ALTER TABLE accounting.period_locks
    ADD CONSTRAINT ck_period_locks_period CHECK (year BETWEEN 2000 AND 2100 AND month BETWEEN 1 AND 12);

ALTER TABLE accounting.journal_counters ADD CONSTRAINT ck_journal_counters_last CHECK (last_number > 0);

-- Yazan işlemin kimliği (üst düzey işlem; savepoint'ten bağımsız): satır/özet ekleme yalnız başlıkla AYNI işlemde yapılabilir.
ALTER TABLE accounting.journals ADD COLUMN created_tx xid8 NOT NULL DEFAULT pg_current_xact_id();
ALTER TABLE accounting.period_locks ADD COLUMN created_tx xid8 NOT NULL DEFAULT pg_current_xact_id();

-- Dönem bakiye özeti (V1): kapanışta üretilen, hesap + para birimi bazında ayın NET hareketi. Append-only; kilitle aynı işlemde yazılır.
ALTER TABLE accounting.period_balances
    ADD CONSTRAINT ck_period_balances_period CHECK (year BETWEEN 2000 AND 2100 AND month BETWEEN 1 AND 12),
    ADD CONSTRAINT ck_period_balances_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_period_balances_value CHECK (amount = round(amount, 2) AND try_amount = round(try_amount, 2) AND (amount <> 0 OR try_amount <> 0)),
    ADD CONSTRAINT fk_period_balances_period FOREIGN KEY (tenant_id, year, month) REFERENCES accounting.period_locks (tenant_id, year, month),
    ADD CONSTRAINT fk_period_balances_account FOREIGN KEY (tenant_id, account_code) REFERENCES accounting.accounts (tenant_id, code);

-- Değer kayıtları değiştirilemez ve silinemez.
CREATE FUNCTION accounting.forbid_change() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% append-only: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER journals_append_only BEFORE UPDATE OR DELETE ON accounting.journals
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER journal_lines_append_only BEFORE UPDATE OR DELETE ON accounting.journal_lines
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER period_locks_append_only BEFORE UPDATE OR DELETE ON accounting.period_locks
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER period_balances_append_only BEFORE UPDATE OR DELETE ON accounting.period_balances
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER accounts_no_delete BEFORE DELETE ON accounting.accounts
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER reversal_requests_no_delete BEFORE DELETE ON accounting.reversal_requests
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER mapping_proposals_no_delete BEFORE DELETE ON accounting.mapping_proposals
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();
CREATE TRIGGER suspense_items_no_delete BEFORE DELETE ON accounting.suspense_items
FOR EACH ROW EXECUTE FUNCTION accounting.forbid_change();

-- Hesap: yalnız aktif → pasif geçişine izin var; kod, tür, ad ve tanım değişmez.
CREATE FUNCTION accounting.guard_accounts() RETURNS trigger AS $$
BEGIN
    IF OLD.is_active = true AND NEW.is_active = false
       AND ROW(NEW.tenant_id, NEW.code, NEW.name, NEW.kind, NEW.created_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
           IS NOT DISTINCT FROM ROW(OLD.tenant_id, OLD.code, OLD.name, OLD.kind, OLD.created_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'accounts: yalnız aktif -> pasif geçişi yapılabilir';
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER accounts_guard BEFORE UPDATE ON accounting.accounts
FOR EACH ROW EXECUTE FUNCTION accounting.guard_accounts();

-- Karar tabloları: yalnız Pending -> Approved/Rejected; istek alanları değişmez. Ters kayıt onayı gerçekten orijinali ters çeviren yevmiyeye bağlanır.
CREATE FUNCTION accounting.guard_reversal_requests() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.journal_id, NEW.entry_date, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.journal_id, OLD.entry_date, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'reversal_requests: karar sonrası değişiklik yasak';
    END IF;
    IF NEW.status = 'Approved' AND NOT EXISTS (
        SELECT 1 FROM accounting.journals r
        WHERE r.tenant_id = NEW.tenant_id AND r.id = NEW.reversal_journal_id AND r.reverses_journal_id = NEW.journal_id AND r.entry_date = NEW.entry_date) THEN
        RAISE EXCEPTION 'reversal_requests: ters kayıt yevmiyesi talebe uymuyor';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER reversal_requests_guard BEFORE UPDATE ON accounting.reversal_requests
FOR EACH ROW EXECUTE FUNCTION accounting.guard_reversal_requests();

CREATE FUNCTION accounting.guard_mapping_proposals() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' OR NEW.status NOT IN ('Approved','Rejected')
       OR ROW(NEW.tenant_id, NEW.id, NEW.source_key, NEW.debit_account, NEW.credit_account, NEW.tax_rate_percent, NEW.tax_account, NEW.requested_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.source_key, OLD.debit_account, OLD.credit_account, OLD.tax_rate_percent, OLD.tax_account, OLD.requested_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'mapping_proposals: karar sonrası değişiklik yasak';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER mapping_proposals_guard BEFORE UPDATE ON accounting.mapping_proposals
FOR EACH ROW EXECUTE FUNCTION accounting.guard_mapping_proposals();

-- Askı kaydı: yalnız Open -> Resolved; tutar, anahtar, para birimi ve olay bilgisi değişmez.
CREATE FUNCTION accounting.guard_suspense_items() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Open' OR NEW.status <> 'Resolved'
       OR ROW(NEW.tenant_id, NEW.id, NEW.source_event_id, NEW.seq, NEW.source_key, NEW.currency, NEW.amount, NEW.description, NEW.occurred_at, NEW.reason, NEW.recorded_at, NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id)
          IS DISTINCT FROM ROW(OLD.tenant_id, OLD.id, OLD.source_event_id, OLD.seq, OLD.source_key, OLD.currency, OLD.amount, OLD.description, OLD.occurred_at, OLD.reason, OLD.recorded_at, OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'suspense_items: yalnız Open -> Resolved geçişi yapılabilir';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM accounting.journals j WHERE j.tenant_id = NEW.tenant_id AND j.id = NEW.journal_id AND j.source_event_id = NEW.source_event_id AND j.source_seq = NEW.seq) THEN
        RAISE EXCEPTION 'suspense_items: çözüm yevmiyesi kaynak olaya uymuyor';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER suspense_items_guard BEFORE UPDATE ON accounting.suspense_items
FOR EACH ROW EXECUTE FUNCTION accounting.guard_suspense_items();

-- Kapalı döneme yevmiye yazılamaz.
CREATE FUNCTION accounting.check_period_open() RETURNS trigger AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM accounting.period_locks p WHERE p.tenant_id = NEW.tenant_id AND p.year = EXTRACT(YEAR FROM NEW.entry_date) AND p.month = EXTRACT(MONTH FROM NEW.entry_date)) THEN
        RAISE EXCEPTION 'Kapalı dönem: % tarihine yevmiye yazılamaz', NEW.entry_date;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER journals_period_open BEFORE INSERT ON accounting.journals
FOR EACH ROW EXECUTE FUNCTION accounting.check_period_open();

-- Defter dengesi: yevmiye başına para birimi toplamı ve TRY karşılığı toplamı sıfır (satır eklenirken, işlem sonunda denetlenir).
CREATE FUNCTION accounting.check_journal_balanced() RETURNS trigger AS $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM accounting.journal_lines
        WHERE tenant_id = NEW.tenant_id AND journal_id = NEW.journal_id
        GROUP BY currency HAVING SUM(amount) <> 0) THEN
        RAISE EXCEPTION 'Dengesiz yevmiye: %', NEW.journal_id;
    END IF;
    -- TRY karşılıkları da yevmiye başına dengelidir (mizan/bilanço TRY tarafı).
    IF (SELECT COALESCE(SUM(try_amount), 0) FROM accounting.journal_lines WHERE tenant_id = NEW.tenant_id AND journal_id = NEW.journal_id) <> 0 THEN
        RAISE EXCEPTION 'TRY karşılığı dengesiz yevmiye: %', NEW.journal_id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER journal_lines_balanced AFTER INSERT ON accounting.journal_lines
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION accounting.check_journal_balanced();

-- Yevmiye bütünlüğü: en az 2 satır; ters kayıt orijinalin tam tersi (hesap + para birimi bazında) ve orijinal ters kayıt değil.
CREATE FUNCTION accounting.check_journal_complete() RETURNS trigger AS $$
BEGIN
    IF (SELECT count(*) FROM accounting.journal_lines WHERE tenant_id = NEW.tenant_id AND journal_id = NEW.id) < 2 THEN
        RAISE EXCEPTION 'Yevmiye en az 2 satır içermelidir: %', NEW.id;
    END IF;
    IF NEW.reverses_journal_id IS NOT NULL THEN
        IF EXISTS (SELECT 1 FROM accounting.journals o WHERE o.tenant_id = NEW.tenant_id AND o.id = NEW.reverses_journal_id AND o.source = 'Reversal') THEN
            RAISE EXCEPTION 'Ters kayıt tekrar ters çevrilemez: %', NEW.id;
        END IF;
        IF EXISTS (
            SELECT 1 FROM (
                SELECT account_code, currency, SUM(amount) AS a, SUM(try_amount) AS t FROM accounting.journal_lines
                WHERE tenant_id = NEW.tenant_id AND journal_id = NEW.id GROUP BY account_code, currency) r
            FULL JOIN (
                SELECT account_code, currency, SUM(amount) AS a, SUM(try_amount) AS t FROM accounting.journal_lines
                WHERE tenant_id = NEW.tenant_id AND journal_id = NEW.reverses_journal_id GROUP BY account_code, currency) o
            USING (account_code, currency)
            WHERE COALESCE(r.a, 0) <> -COALESCE(o.a, 0) OR COALESCE(r.t, 0) <> -COALESCE(o.t, 0)) THEN
            RAISE EXCEPTION 'Ters kayıt orijinalin tersi değil: %', NEW.id;
        END IF;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;
CREATE CONSTRAINT TRIGGER journals_complete AFTER INSERT ON accounting.journals
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION accounting.check_journal_complete();

-- Satır yalnız başlığıyla AYNI işlemde eklenebilir: eski/kapalı döneme ya da mevcut yevmiyeye sonradan (dengeli çift) satır sızdırılamaz.
CREATE FUNCTION accounting.check_line_header_same_tx() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM accounting.journals j
        WHERE j.tenant_id = NEW.tenant_id AND j.id = NEW.journal_id AND j.created_tx = pg_current_xact_id()) THEN
        RAISE EXCEPTION 'Yevmiye satırı yalnız başlığıyla aynı işlemde eklenebilir: %', NEW.journal_id;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER journal_lines_same_tx BEFORE INSERT ON accounting.journal_lines
FOR EACH ROW EXECUTE FUNCTION accounting.check_line_header_same_tx();

-- Dönem özeti yalnız dönem kilidiyle AYNI işlemde yazılır (sonradan sahte özet eklenemez).
CREATE FUNCTION accounting.check_balance_lock_same_tx() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM accounting.period_locks p
        WHERE p.tenant_id = NEW.tenant_id AND p.year = NEW.year AND p.month = NEW.month AND p.created_tx = pg_current_xact_id()) THEN
        RAISE EXCEPTION 'Dönem bakiye özeti yalnız dönem kilidiyle aynı işlemde yazılır: %-%', NEW.year, NEW.month;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER period_balances_same_tx BEFORE INSERT ON accounting.period_balances
FOR EACH ROW EXECUTE FUNCTION accounting.check_balance_lock_same_tx();");
        
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Defter/dönem/özet/askı kaydı (denetim kanıtı) varken geri dönülmez; kayıtlar silinmez (Finance fb_cash kalıbı).
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM accounting.journals) OR EXISTS (SELECT 1 FROM accounting.period_locks)
       OR EXISTS (SELECT 1 FROM accounting.period_balances) OR EXISTS (SELECT 1 FROM accounting.suspense_items) THEN
        RAISE EXCEPTION 'Muhasebe defter/dönem/askı kaydı var; geri dönüş yapılamaz (kayıtlar silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS period_balances_same_tx ON accounting.period_balances;
DROP FUNCTION IF EXISTS accounting.check_balance_lock_same_tx();
DROP TRIGGER IF EXISTS journal_lines_same_tx ON accounting.journal_lines;
DROP FUNCTION IF EXISTS accounting.check_line_header_same_tx();
DROP TRIGGER IF EXISTS period_balances_append_only ON accounting.period_balances;
DROP TRIGGER IF EXISTS journals_complete ON accounting.journals;
DROP FUNCTION IF EXISTS accounting.check_journal_complete();
DROP TRIGGER IF EXISTS journal_lines_balanced ON accounting.journal_lines;
DROP FUNCTION IF EXISTS accounting.check_journal_balanced();
DROP TRIGGER IF EXISTS journals_period_open ON accounting.journals;
DROP FUNCTION IF EXISTS accounting.check_period_open();
DROP TRIGGER IF EXISTS suspense_items_guard ON accounting.suspense_items;
DROP FUNCTION IF EXISTS accounting.guard_suspense_items();
DROP TRIGGER IF EXISTS mapping_proposals_guard ON accounting.mapping_proposals;
DROP FUNCTION IF EXISTS accounting.guard_mapping_proposals();
DROP TRIGGER IF EXISTS reversal_requests_guard ON accounting.reversal_requests;
DROP FUNCTION IF EXISTS accounting.guard_reversal_requests();
DROP TRIGGER IF EXISTS accounts_guard ON accounting.accounts;
DROP FUNCTION IF EXISTS accounting.guard_accounts();
DROP TRIGGER IF EXISTS suspense_items_no_delete ON accounting.suspense_items;
DROP TRIGGER IF EXISTS mapping_proposals_no_delete ON accounting.mapping_proposals;
DROP TRIGGER IF EXISTS reversal_requests_no_delete ON accounting.reversal_requests;
DROP TRIGGER IF EXISTS accounts_no_delete ON accounting.accounts;
DROP TRIGGER IF EXISTS period_locks_append_only ON accounting.period_locks;
DROP TRIGGER IF EXISTS journal_lines_append_only ON accounting.journal_lines;
DROP TRIGGER IF EXISTS journals_append_only ON accounting.journals;
DROP FUNCTION IF EXISTS accounting.forbid_change();");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "journal_counters",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "journal_lines",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "mapping_proposals",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "period_balances",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "period_locks",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "reversal_requests",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "suspense_items",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "journals",
                schema: "accounting");
        }
    }
}
