using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TableOps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_operations_kind",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_operation_lines_amount",
                schema: "finance",
                table: "vault_operation_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_ledger_entries_account",
                schema: "finance",
                table: "vault_ledger_entries");

            migrationBuilder.AddColumn<Guid>(
                name: "drop_session_id",
                schema: "finance",
                table: "vault_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reverses_id",
                schema: "finance",
                table: "vault_operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "table_code",
                schema: "finance",
                table: "vault_operations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "variance_flagged",
                schema: "finance",
                table: "vault_operations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "expected",
                schema: "finance",
                table: "vault_operation_lines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "table_code",
                schema: "finance",
                table: "vault_ledger_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "drop_count_sessions",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    opened_by = table.Column<Guid>(type: "uuid", nullable: false),
                    opened_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    opened_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    opened_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    closed_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    closed_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drop_count_sessions", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_drop_count_sessions_closed", "(status = 'Closed') = (closed_at IS NOT NULL AND closed_by IS NOT NULL)");
                    table.CheckConstraint("ck_drop_count_sessions_status", "status IN ('Open','Closed')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_vault_operations_tenant_id_drop_session_id_requested_at",
                schema: "finance",
                table: "vault_operations",
                columns: new[] { "tenant_id", "drop_session_id", "requested_at" },
                filter: "drop_session_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vault_operations_tenant_id_kind_requested_at",
                schema: "finance",
                table: "vault_operations",
                columns: new[] { "tenant_id", "kind", "requested_at" },
                filter: "table_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vault_operations_tenant_id_reverses_id",
                schema: "finance",
                table: "vault_operations",
                columns: new[] { "tenant_id", "reverses_id" },
                unique: true,
                filter: "reverses_id IS NOT NULL AND status <> 'Rejected'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vault_operations_kind",
                schema: "finance",
                table: "vault_operations",
                sql: "kind IN ('ExternalIn','ExternalOut','DrawerIssue','DrawerReturn','Count','TableFill','TableCredit','TableDrop','TableDropCorrection')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vault_operations_table",
                schema: "finance",
                table: "vault_operations",
                sql: "(kind IN ('TableFill','TableCredit','TableDrop','TableDropCorrection')) = (table_code IS NOT NULL) AND (kind IN ('TableDrop','TableDropCorrection')) = (drop_session_id IS NOT NULL) AND (kind = 'TableDropCorrection') = (reverses_id IS NOT NULL) AND (variance_flagged = false OR kind = 'TableDrop')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vault_operations_table_four_eyes",
                schema: "finance",
                table: "vault_operations",
                sql: "kind NOT IN ('TableFill','TableCredit','TableDrop','TableDropCorrection') OR second_approval_required");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vault_operation_lines_amount",
                schema: "finance",
                table: "vault_operation_lines",
                sql: "amount > 0 AND (expected IS NULL OR expected >= 0)");

            migrationBuilder.CreateIndex(
                name: "ix_vault_ledger_entries_tenant_id_table_code_instrument_curren",
                schema: "finance",
                table: "vault_ledger_entries",
                columns: new[] { "tenant_id", "table_code", "instrument", "currency" },
                filter: "account = 'Table'")
                .Annotation("Npgsql:IndexInclude", new[] { "amount" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_vault_ledger_entries_account",
                schema: "finance",
                table: "vault_ledger_entries",
                sql: "account IN ('Vault','Drawer','External','Table','Drop')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_vault_ledger_entries_table",
                schema: "finance",
                table: "vault_ledger_entries",
                sql: "(account IN ('Table','Drop')) = (table_code IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_drop_count_sessions_tenant_id",
                schema: "finance",
                table: "drop_count_sessions",
                column: "tenant_id",
                unique: true,
                filter: "status = 'Open'");

            migrationBuilder.CreateIndex(
                name: "ix_drop_count_sessions_tenant_id_opened_at_id",
                schema: "finance",
                table: "drop_count_sessions",
                columns: new[] { "tenant_id", "opened_at", "id" });

            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION finance.guard_vault_operation_update() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'vault_operations: karar verilmiş işlem değişmez';
    END IF;
    IF NEW.status NOT IN ('Approved', 'Rejected') THEN
        RAISE EXCEPTION 'vault_operations: yalnız Pending''den karara geçilebilir';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.kind, NEW.shift_id, NEW.note, NEW.requested_at, NEW.requested_by, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.second_approval_required,
           NEW.table_code, NEW.drop_session_id, NEW.reverses_id, NEW.variance_flagged)
       IS DISTINCT FROM
       ROW(OLD.tenant_id, OLD.id, OLD.kind, OLD.shift_id, OLD.note, OLD.requested_at, OLD.requested_by, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.second_approval_required,
           OLD.table_code, OLD.drop_session_id, OLD.reverses_id, OLD.variance_flagged) THEN
        RAISE EXCEPTION 'vault_operations: istek alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

-- Sayım girişi aynı kiracının açık oturumuna yazılır; düzeltme aynı kiracının, aynı masa ve oturumdaki onaylı sayımını ters çevirir.
CREATE FUNCTION finance.check_vault_operation_table() RETURNS trigger AS $$
BEGIN
    IF NEW.kind = 'TableDrop' AND NOT EXISTS (
        SELECT 1 FROM finance.drop_count_sessions WHERE tenant_id = NEW.tenant_id AND id = NEW.drop_session_id AND status = 'Open') THEN
        RAISE EXCEPTION 'vault_operations: sayım oturumu yok ya da açık değil';
    END IF;
    IF NEW.kind = 'TableDropCorrection' AND NOT EXISTS (
        SELECT 1 FROM finance.vault_operations
        WHERE tenant_id = NEW.tenant_id AND id = NEW.reverses_id AND kind = 'TableDrop' AND status = 'Approved'
          AND table_code = NEW.table_code AND drop_session_id = NEW.drop_session_id) THEN
        RAISE EXCEPTION 'vault_operations: düzeltilen sayım bulunamadı ya da onaylı değil';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER vault_operations_table BEFORE INSERT ON finance.vault_operations
FOR EACH ROW WHEN (NEW.table_code IS NOT NULL) EXECUTE FUNCTION finance.check_vault_operation_table();

-- Masa defter stoğu eksiye düşemez (eşzamanlı iki credit masa başına serileştirilir).
CREATE FUNCTION finance.check_table_ledger_stock() RETURNS trigger AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(hashtextextended(NEW.tenant_id::text || '/' || NEW.table_code, 0));
    IF (SELECT COALESCE(SUM(amount), 0) FROM finance.vault_ledger_entries
        WHERE tenant_id = NEW.tenant_id AND account = 'Table' AND table_code = NEW.table_code AND instrument = NEW.instrument AND currency = NEW.currency) < 0 THEN
        RAISE EXCEPTION USING ERRCODE = 'SG002', MESSAGE = 'Masa defter stoğu eksiye düşemez: ' || NEW.table_code;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER vault_ledger_entries_table_stock AFTER INSERT ON finance.vault_ledger_entries
FOR EACH ROW WHEN (NEW.account = 'Table') EXECUTE FUNCTION finance.check_table_ledger_stock();

-- Sayım oturumu: silinmez; yalnız Open''dan Closed''a tek yönlü geçer, açılış alanları değişmez.
CREATE FUNCTION finance.guard_drop_session_update() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'drop_count_sessions: silinemez';
    END IF;
    IF OLD.status <> 'Open' OR NEW.status <> 'Closed' THEN
        RAISE EXCEPTION 'drop_count_sessions: yalnız açık oturum kapatılabilir';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.business_date, NEW.opened_at, NEW.opened_by, NEW.opened_terminal, NEW.opened_reason_code, NEW.opened_correlation_id)
       IS DISTINCT FROM
       ROW(OLD.tenant_id, OLD.id, OLD.business_date, OLD.opened_at, OLD.opened_by, OLD.opened_terminal, OLD.opened_reason_code, OLD.opened_correlation_id) THEN
        RAISE EXCEPTION 'drop_count_sessions: açılış alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER drop_count_sessions_guard BEFORE UPDATE OR DELETE ON finance.drop_count_sessions
FOR EACH ROW EXECUTE FUNCTION finance.guard_drop_session_update();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

            // Geri alma: masa işlemleri (fill, credit, drop) kaldırılır; ana kasa bakiyesi bu işlemlerin defter etkisi kadar geri düzeltilir.
            migrationBuilder.Sql(@"
UPDATE finance.vault_balances b SET amount = b.amount - s.total
FROM (SELECT e.tenant_id, e.instrument, e.currency, SUM(e.amount) AS total
      FROM finance.vault_ledger_entries e JOIN finance.vault_operations o ON o.tenant_id = e.tenant_id AND o.id = e.operation_id
      WHERE e.account = 'Vault' AND o.table_code IS NOT NULL GROUP BY e.tenant_id, e.instrument, e.currency) s
WHERE b.tenant_id = s.tenant_id AND b.instrument = s.instrument AND b.currency = s.currency;
ALTER TABLE finance.vault_count_results DISABLE TRIGGER USER;
ALTER TABLE finance.vault_ledger_entries DISABLE TRIGGER USER;
ALTER TABLE finance.vault_operation_lines DISABLE TRIGGER USER;
ALTER TABLE finance.vault_operations DISABLE TRIGGER USER;
DELETE FROM finance.vault_count_results WHERE operation_id IN (SELECT id FROM finance.vault_operations WHERE table_code IS NOT NULL);
DELETE FROM finance.vault_ledger_entries WHERE operation_id IN (SELECT id FROM finance.vault_operations WHERE table_code IS NOT NULL);
DELETE FROM finance.vault_operation_lines WHERE operation_id IN (SELECT id FROM finance.vault_operations WHERE table_code IS NOT NULL);
DELETE FROM finance.vault_operations WHERE table_code IS NOT NULL;
ALTER TABLE finance.vault_count_results ENABLE TRIGGER USER;
ALTER TABLE finance.vault_ledger_entries ENABLE TRIGGER USER;
ALTER TABLE finance.vault_operation_lines ENABLE TRIGGER USER;
ALTER TABLE finance.vault_operations ENABLE TRIGGER USER;");
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS drop_count_sessions_guard ON finance.drop_count_sessions;
DROP TRIGGER IF EXISTS vault_ledger_entries_table_stock ON finance.vault_ledger_entries;
DROP TRIGGER IF EXISTS vault_operations_table ON finance.vault_operations;
DROP FUNCTION IF EXISTS finance.guard_drop_session_update();
DROP FUNCTION IF EXISTS finance.check_table_ledger_stock();
DROP FUNCTION IF EXISTS finance.check_vault_operation_table();
CREATE OR REPLACE FUNCTION finance.guard_vault_operation_update() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'vault_operations: karar verilmiş işlem değişmez';
    END IF;
    IF NEW.status NOT IN ('Approved', 'Rejected') THEN
        RAISE EXCEPTION 'vault_operations: yalnız Pending''den karara geçilebilir';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.kind, NEW.shift_id, NEW.note, NEW.requested_at, NEW.requested_by, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.second_approval_required)
       IS DISTINCT FROM
       ROW(OLD.tenant_id, OLD.id, OLD.kind, OLD.shift_id, OLD.note, OLD.requested_at, OLD.requested_by, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.second_approval_required) THEN
        RAISE EXCEPTION 'vault_operations: istek alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;");
            migrationBuilder.DropTable(
                name: "drop_count_sessions",
                schema: "finance");

            migrationBuilder.DropIndex(
                name: "ix_vault_operations_tenant_id_drop_session_id_requested_at",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropIndex(
                name: "ix_vault_operations_tenant_id_kind_requested_at",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropIndex(
                name: "ix_vault_operations_tenant_id_reverses_id",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_operations_kind",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_operations_table",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_operations_table_four_eyes",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_operation_lines_amount",
                schema: "finance",
                table: "vault_operation_lines");

            migrationBuilder.DropIndex(
                name: "ix_vault_ledger_entries_tenant_id_table_code_instrument_curren",
                schema: "finance",
                table: "vault_ledger_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_ledger_entries_account",
                schema: "finance",
                table: "vault_ledger_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vault_ledger_entries_table",
                schema: "finance",
                table: "vault_ledger_entries");

            migrationBuilder.DropColumn(
                name: "drop_session_id",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropColumn(
                name: "reverses_id",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropColumn(
                name: "table_code",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropColumn(
                name: "variance_flagged",
                schema: "finance",
                table: "vault_operations");

            migrationBuilder.DropColumn(
                name: "expected",
                schema: "finance",
                table: "vault_operation_lines");

            migrationBuilder.DropColumn(
                name: "table_code",
                schema: "finance",
                table: "vault_ledger_entries");

            // Geri alınan sürümde masa işlemi satırları kalır (append-only); eski kural yalnız yeni satırlara uygulanır (NOT VALID).
            migrationBuilder.Sql("ALTER TABLE finance.vault_operations ADD CONSTRAINT ck_vault_operations_kind CHECK (kind IN ('ExternalIn','ExternalOut','DrawerIssue','DrawerReturn','Count')) NOT VALID;");

            // Geri alınan sürümde masa işlemi satırları kalır (append-only); eski kural yalnız yeni satırlara uygulanır (NOT VALID).
            migrationBuilder.Sql("ALTER TABLE finance.vault_operation_lines ADD CONSTRAINT ck_vault_operation_lines_amount CHECK (amount > 0) NOT VALID;");

            // Geri alınan sürümde masa işlemi satırları kalır (append-only); eski kural yalnız yeni satırlara uygulanır (NOT VALID).
            migrationBuilder.Sql("ALTER TABLE finance.vault_ledger_entries ADD CONSTRAINT ck_vault_ledger_entries_account CHECK (account IN ('Vault','Drawer','External')) NOT VALID;");
        }
    }
}
