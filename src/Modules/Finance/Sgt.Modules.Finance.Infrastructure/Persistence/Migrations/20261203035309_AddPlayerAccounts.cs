using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "player_account_balances",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_account_balances", x => new { x.tenant_id, x.player_id, x.instrument, x.currency });
                    table.CheckConstraint("ck_player_account_balances_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_player_account_balances_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.CheckConstraint("ck_player_account_balances_non_negative", "amount >= 0");
                });

            migrationBuilder.CreateTable(
                name: "player_account_transactions",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    table_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    loss_base = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_account_transactions", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_player_account_transactions_amount", "amount <> 0 AND (kind IN ('HandResult','ChipAdjustment') OR amount > 0)");
                    table.CheckConstraint("ck_player_account_transactions_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_player_account_transactions_discount", "(kind = 'Discount') = (discount_percent IS NOT NULL AND loss_base IS NOT NULL AND second_approval_required)");
                    table.CheckConstraint("ck_player_account_transactions_four_eyes", "NOT second_approval_required OR decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_player_account_transactions_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.CheckConstraint("ck_player_account_transactions_kind", "kind IN ('BuyIn','PlaqueExchange','HandResult','CashOut','Discount')");
                    table.CheckConstraint("ck_player_account_transactions_pending", "(status = 'Pending') = (decided_by IS NULL)");
                    table.CheckConstraint("ck_player_account_transactions_percent", "discount_percent IS NULL OR (discount_percent >= 0 AND discount_percent <= 100)");
                    table.CheckConstraint("ck_player_account_transactions_shift", "(kind IN ('BuyIn','CashOut')) = (shift_id IS NOT NULL)");
                    table.CheckConstraint("ck_player_account_transactions_status", "status IN ('Pending','Approved','Rejected')");
                    table.CheckConstraint("ck_player_account_transactions_table", "(kind IN ('PlaqueExchange','HandResult')) = (table_code IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "player_ledger_entries",
                schema: "finance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    holder = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    table_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_player_ledger_entries", x => x.id);
                    table.CheckConstraint("ck_player_ledger_entries_amount", "amount <> 0");
                    table.CheckConstraint("ck_player_ledger_entries_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_player_ledger_entries_holder", "holder IN ('Player','Drawer','Table','Outside','House')");
                    table.CheckConstraint("ck_player_ledger_entries_instrument", "instrument IN ('Cash','Chips','Plaque')");
                    table.CheckConstraint("ck_player_ledger_entries_shift", "(holder = 'Drawer') = (shift_id IS NOT NULL)");
                    table.CheckConstraint("ck_player_ledger_entries_table", "(holder = 'Table') = (table_code IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_player_ledger_entries_player_account_transactions_tenant_id",
                        columns: x => new { x.tenant_id, x.transaction_id },
                        principalSchema: "finance",
                        principalTable: "player_account_transactions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_player_account_transactions_tenant_id_player_id_currency_re",
                schema: "finance",
                table: "player_account_transactions",
                columns: new[] { "tenant_id", "player_id", "currency", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_player_account_transactions_tenant_id_player_id_requested_a",
                schema: "finance",
                table: "player_account_transactions",
                columns: new[] { "tenant_id", "player_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_player_ledger_entries_tenant_id_occurred_at",
                schema: "finance",
                table: "player_ledger_entries",
                columns: new[] { "tenant_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_player_ledger_entries_tenant_id_shift_id",
                schema: "finance",
                table: "player_ledger_entries",
                columns: new[] { "tenant_id", "shift_id" },
                filter: "shift_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_player_ledger_entries_tenant_id_transaction_id",
                schema: "finance",
                table: "player_ledger_entries",
                columns: new[] { "tenant_id", "transaction_id" });

            migrationBuilder.CreateIndex(
                name: "ix_player_account_transactions_tenant_id_shift_id",
                schema: "finance",
                table: "player_account_transactions",
                columns: new[] { "tenant_id", "shift_id" },
                filter: "shift_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_player_account_transactions_tenant_id_requested_by_requeste",
                schema: "finance",
                table: "player_account_transactions",
                columns: new[] { "tenant_id", "requested_by", "requested_at" },
                filter: "kind = 'HandResult'");

            migrationBuilder.CreateIndex(
                name: "ix_player_ledger_entries_tenant_id_table_code_currency",
                schema: "finance",
                table: "player_ledger_entries",
                columns: new[] { "tenant_id", "table_code", "currency" },
                filter: "holder = 'Table'");

            // Vardiya-tesis denetimi FK yerine tetikleyiciyle yapılır (cashier_shifts tesis anahtarlı bileşik PK taşımaz) ve yalnız INSERT'te çalışır:
            // vardiya satırı silinmez/başka tesise taşınmaz varsayımına dayanır; bozulursa tetikleyici UPDATE'e de genişletilmelidir.
            // Oyuncu hesabı değer kayıtları değiştirilemez; defter araç/para birimi bazında dengelidir; onaylı işlemin satırı vardır;
            // başlıkta karardan sonra hiçbir alan değişmez (Spec 017 KK9). Genel reddetme işlevi AddVault'tan gelir.
            migrationBuilder.Sql(@"
CREATE TRIGGER player_ledger_entries_append_only BEFORE UPDATE OR DELETE ON finance.player_ledger_entries
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();
CREATE TRIGGER player_account_transactions_no_delete BEFORE DELETE ON finance.player_account_transactions
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();

CREATE FUNCTION finance.guard_player_account_transaction_update() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'player_account_transactions: karar verilmiş işlem değişmez';
    END IF;
    IF NEW.status NOT IN ('Approved', 'Rejected') THEN
        RAISE EXCEPTION 'player_account_transactions: yalnız Pending''den karara geçilebilir';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.player_id, NEW.kind, NEW.instrument, NEW.currency, NEW.amount, NEW.shift_id, NEW.table_code, NEW.note,
           NEW.requested_at, NEW.requested_by, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.second_approval_required, NEW.discount_percent, NEW.loss_base)
       IS DISTINCT FROM
       ROW(OLD.tenant_id, OLD.id, OLD.player_id, OLD.kind, OLD.instrument, OLD.currency, OLD.amount, OLD.shift_id, OLD.table_code, OLD.note,
           OLD.requested_at, OLD.requested_by, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.second_approval_required, OLD.discount_percent, OLD.loss_base) THEN
        RAISE EXCEPTION 'player_account_transactions: istek alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER player_account_transactions_guard_update BEFORE UPDATE ON finance.player_account_transactions
FOR EACH ROW EXECUTE FUNCTION finance.guard_player_account_transaction_update();

CREATE FUNCTION finance.check_player_account_shift() RETURNS trigger AS $$
BEGIN
    IF NEW.shift_id IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM finance.cashier_shifts WHERE id = NEW.shift_id AND tenant_id = NEW.tenant_id) THEN
        RAISE EXCEPTION '%: vardiya bu tesise ait değil', TG_TABLE_NAME;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER player_ledger_entries_shift BEFORE INSERT ON finance.player_ledger_entries
FOR EACH ROW EXECUTE FUNCTION finance.check_player_account_shift();
CREATE TRIGGER player_account_transactions_shift BEFORE INSERT ON finance.player_account_transactions
FOR EACH ROW EXECUTE FUNCTION finance.check_player_account_shift();

CREATE FUNCTION finance.check_player_ledger_balanced() RETURNS trigger AS $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM finance.player_ledger_entries
        WHERE tenant_id = NEW.tenant_id AND transaction_id = NEW.transaction_id
        GROUP BY currency, instrument HAVING SUM(amount) <> 0) THEN
        RAISE EXCEPTION 'Dengesiz oyuncu hesabı defteri: işlem %', NEW.transaction_id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER player_ledger_entries_balanced AFTER INSERT ON finance.player_ledger_entries
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_player_ledger_balanced();

CREATE FUNCTION finance.check_player_account_transaction_has_entries() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'Approved' AND NOT EXISTS (
        SELECT 1 FROM finance.player_ledger_entries WHERE tenant_id = NEW.tenant_id AND transaction_id = NEW.id) THEN
        RAISE EXCEPTION 'Onaylı oyuncu hesabı işleminin defter satırı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER player_account_transactions_has_entries AFTER INSERT OR UPDATE ON finance.player_account_transactions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_player_account_transaction_has_entries();

-- Masa eksiye düşemez (el sonu kazancı): kazanç satırı yazan işlemde masanın chip stoğu commit'te eksi olamaz. Aynı masaya eşzamanlı iki kazanç
-- birbirini görsün diye masa başına danışma kilidi alınır (kilit commit'e kadar tutulur; ikinci işlem birincinin satırlarını görerek kontrol eder).
CREATE FUNCTION finance.check_table_stock() RETURNS trigger AS $$
BEGIN
    IF NEW.kind = 'HandResult' AND NEW.amount > 0 THEN
        PERFORM pg_advisory_xact_lock(hashtextextended(NEW.tenant_id::text || ':' || NEW.table_code || ':' || NEW.currency, 0));
        IF (SELECT COALESCE(SUM(e.amount), 0) FROM finance.player_ledger_entries e
            WHERE e.tenant_id = NEW.tenant_id AND e.holder = 'Table' AND e.table_code = NEW.table_code
              AND e.instrument = 'Chips' AND e.currency = NEW.currency) < 0 THEN
            RAISE EXCEPTION 'Masa % eksiye düşemez: el sonu kazancı masa stoğunu aşıyor (%)', NEW.table_code, NEW.id USING ERRCODE = 'SG001';
        END IF;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER player_account_transactions_table_stock AFTER INSERT ON finance.player_account_transactions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_table_stock();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Önce tablolar (tetikleyicileri onlarla düşer), sonra işlevler.
            migrationBuilder.DropTable(
                name: "player_account_balances",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "player_ledger_entries",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "player_account_transactions",
                schema: "finance");

            migrationBuilder.Sql(@"
DROP FUNCTION IF EXISTS finance.check_table_stock();
DROP FUNCTION IF EXISTS finance.check_player_account_transaction_has_entries();
DROP FUNCTION IF EXISTS finance.check_player_ledger_balanced();
DROP FUNCTION IF EXISTS finance.check_player_account_shift();
DROP FUNCTION IF EXISTS finance.guard_player_account_transaction_update();");
        }
    }
}
