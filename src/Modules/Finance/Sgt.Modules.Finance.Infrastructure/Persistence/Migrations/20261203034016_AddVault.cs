using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vault_balances",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vault_balances", x => new { x.tenant_id, x.instrument, x.currency });
                    table.CheckConstraint("ck_vault_balances_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_vault_balances_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.CheckConstraint("ck_vault_balances_non_negative", "amount >= 0");
                });

            migrationBuilder.CreateTable(
                name: "vault_operations",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    second_approval_required = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_vault_operations", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_vault_operations_four_eyes", "NOT second_approval_required OR decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_vault_operations_kind", "kind IN ('ExternalIn','ExternalOut','DrawerIssue','DrawerReturn','Count')");
                    table.CheckConstraint("ck_vault_operations_pending", "(status = 'Pending') = (decided_by IS NULL)");
                    table.CheckConstraint("ck_vault_operations_shift", "(kind IN ('DrawerIssue','DrawerReturn')) = (shift_id IS NOT NULL)");
                    table.CheckConstraint("ck_vault_operations_status", "status IN ('Pending','Approved','Rejected')");
                });

            migrationBuilder.CreateTable(
                name: "vault_count_results",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    expected = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    counted = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vault_count_results", x => new { x.tenant_id, x.operation_id, x.instrument, x.currency });
                    table.CheckConstraint("ck_vault_count_results_amounts", "expected >= 0 AND counted >= 0");
                    table.CheckConstraint("ck_vault_count_results_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_vault_count_results_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.ForeignKey(
                        name: "fk_vault_count_results_vault_operations_tenant_id_operation_id",
                        columns: x => new { x.tenant_id, x.operation_id },
                        principalSchema: "finance",
                        principalTable: "vault_operations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vault_ledger_entries",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vault_ledger_entries", x => x.id);
                    table.CheckConstraint("ck_vault_ledger_entries_account", "account IN ('Vault','Drawer','External')");
                    table.CheckConstraint("ck_vault_ledger_entries_amount", "amount <> 0");
                    table.CheckConstraint("ck_vault_ledger_entries_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_vault_ledger_entries_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.CheckConstraint("ck_vault_ledger_entries_shift", "(account = 'Drawer') = (shift_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_vault_ledger_entries_vault_operations_tenant_id_operation_id",
                        columns: x => new { x.tenant_id, x.operation_id },
                        principalSchema: "finance",
                        principalTable: "vault_operations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vault_operation_lines",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vault_operation_lines", x => new { x.tenant_id, x.operation_id, x.instrument, x.currency });
                    table.CheckConstraint("ck_vault_operation_lines_amount", "amount > 0");
                    table.CheckConstraint("ck_vault_operation_lines_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_vault_operation_lines_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.ForeignKey(
                        name: "fk_vault_operation_lines_vault_operations_tenant_id_operation_",
                        columns: x => new { x.tenant_id, x.operation_id },
                        principalSchema: "finance",
                        principalTable: "vault_operations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vault_ledger_entries_tenant_id_operation_id",
                schema: "finance",
                table: "vault_ledger_entries",
                columns: new[] { "tenant_id", "operation_id" });

            migrationBuilder.CreateIndex(
                name: "ix_vault_ledger_entries_tenant_id_shift_id",
                schema: "finance",
                table: "vault_ledger_entries",
                columns: new[] { "tenant_id", "shift_id" },
                filter: "shift_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vault_operations_tenant_id_shift_id",
                schema: "finance",
                table: "vault_operations",
                columns: new[] { "tenant_id", "shift_id" },
                filter: "shift_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_vault_operations_tenant_id_requested_at_id",
                schema: "finance",
                table: "vault_operations",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_vault_operations_tenant_id_status_requested_at",
                schema: "finance",
                table: "vault_operations",
                columns: new[] { "tenant_id", "status", "requested_at" });

            // Vardiya-tesis denetimi cashier_shifts FK'si yerine tetikleyiciyle yapılır (vardiya tablosu tesis anahtarlı bileşik PK taşımaz) ve yalnız INSERT'te
            // çalışır: vardiya satırı silinmez/başka tesise taşınmaz (silme yolu yok, tenant_id değişmez). Bu varsayım bozulursa tetikleyici UPDATE'e de genişletilmelidir.
            // Ana kasa değer kayıtları değiştirilemez; defter para birimi/araç bazında dengelidir; onaylı işlemin satırı vardır;
            // başlıkta onaydan sonra hiçbir alan değişmez (Spec 015 KK7).
            migrationBuilder.Sql(@"
CREATE FUNCTION finance.reject_vault_record_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION '% append-only: % yasak', TG_TABLE_NAME, TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER vault_operation_lines_append_only BEFORE UPDATE OR DELETE ON finance.vault_operation_lines
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();
CREATE TRIGGER vault_ledger_entries_append_only BEFORE UPDATE OR DELETE ON finance.vault_ledger_entries
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();
CREATE TRIGGER vault_count_results_append_only BEFORE UPDATE OR DELETE ON finance.vault_count_results
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();
CREATE TRIGGER vault_operations_no_delete BEFORE DELETE ON finance.vault_operations
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();

CREATE FUNCTION finance.guard_vault_operation_update() RETURNS trigger AS $$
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
$$ LANGUAGE plpgsql;

CREATE TRIGGER vault_operations_guard_update BEFORE UPDATE ON finance.vault_operations
FOR EACH ROW EXECUTE FUNCTION finance.guard_vault_operation_update();

CREATE FUNCTION finance.check_vault_entry_shift() RETURNS trigger AS $$
BEGIN
    IF NEW.shift_id IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM finance.cashier_shifts WHERE id = NEW.shift_id AND tenant_id = NEW.tenant_id) THEN
        RAISE EXCEPTION 'vault_ledger_entries: vardiya bu tesise ait değil';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER vault_ledger_entries_shift BEFORE INSERT ON finance.vault_ledger_entries
FOR EACH ROW EXECUTE FUNCTION finance.check_vault_entry_shift();

CREATE FUNCTION finance.check_vault_operation_shift() RETURNS trigger AS $$
BEGIN
    IF NEW.shift_id IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM finance.cashier_shifts WHERE id = NEW.shift_id AND tenant_id = NEW.tenant_id) THEN
        RAISE EXCEPTION 'vault_operations: vardiya bu tesise ait değil';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER vault_operations_shift BEFORE INSERT ON finance.vault_operations
FOR EACH ROW EXECUTE FUNCTION finance.check_vault_operation_shift();

CREATE FUNCTION finance.check_vault_ledger_balanced() RETURNS trigger AS $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM finance.vault_ledger_entries
        WHERE tenant_id = NEW.tenant_id AND operation_id = NEW.operation_id
        GROUP BY currency, instrument HAVING SUM(amount) <> 0) THEN
        RAISE EXCEPTION 'Dengesiz ana kasa defteri: işlem %', NEW.operation_id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER vault_ledger_entries_balanced AFTER INSERT ON finance.vault_ledger_entries
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_vault_ledger_balanced();

CREATE FUNCTION finance.check_vault_operation_has_entries() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'Approved' AND NEW.kind <> 'Count' AND NOT EXISTS (
        SELECT 1 FROM finance.vault_ledger_entries WHERE tenant_id = NEW.tenant_id AND operation_id = NEW.id) THEN
        RAISE EXCEPTION 'Onaylı ana kasa işleminin defter satırı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER vault_operations_has_entries AFTER INSERT OR UPDATE ON finance.vault_operations
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_vault_operation_has_entries();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Önce tablolar (tetikleyicileri onlarla düşer), sonra tetikleyici işlevleri; genel reddetme işlevi en son
            // (AddPlayerAccounts/AddMarkersAndCrypto'nun tetikleyicileri bu işlevi kullanır; onların Down'ı bu Down'dan önce çalışır).
            migrationBuilder.DropTable(
                name: "vault_balances",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "vault_count_results",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "vault_ledger_entries",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "vault_operation_lines",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "vault_operations",
                schema: "finance");

            migrationBuilder.Sql(@"
DROP FUNCTION IF EXISTS finance.check_vault_operation_has_entries();
DROP FUNCTION IF EXISTS finance.check_vault_ledger_balanced();
DROP FUNCTION IF EXISTS finance.check_vault_operation_shift();
DROP FUNCTION IF EXISTS finance.check_vault_entry_shift();
DROP FUNCTION IF EXISTS finance.guard_vault_operation_update();
DROP FUNCTION IF EXISTS finance.reject_vault_record_mutation();");
        }
    }
}
