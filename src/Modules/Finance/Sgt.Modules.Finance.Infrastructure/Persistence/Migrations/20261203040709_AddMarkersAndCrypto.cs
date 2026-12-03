using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMarkersAndCrypto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_player_account_transactions_kind",
                schema: "finance",
                table: "player_account_transactions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_player_account_transactions_shift",
                schema: "finance",
                table: "player_account_transactions");

            migrationBuilder.CreateTable(
                name: "crypto_purchases",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    network = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tx_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    crypto_amount = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    try_equivalent = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    approved_try_equivalent = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crypto_purchases", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_crypto_purchases_amounts", "crypto_amount > 0 AND rate > 0 AND amount > 0 AND try_equivalent > 0 AND (approved_try_equivalent IS NULL OR approved_try_equivalent > 0)");
                    table.CheckConstraint("ck_crypto_purchases_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_crypto_purchases_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_crypto_purchases_pending", "(status = 'Pending') = (decided_by IS NULL)");
                    table.CheckConstraint("ck_crypto_purchases_reference", "tx_reference IS NULL OR (length(tx_reference) BETWEEN 1 AND 100 AND tx_reference = upper(btrim(tx_reference)))");
                    table.CheckConstraint("ck_crypto_purchases_status", "status IN ('Pending','Approved','Rejected')");
                    table.CheckConstraint("ck_crypto_purchases_target", "target IN ('Chips','Plaque')");
                    table.CheckConstraint("ck_crypto_purchases_transaction", "(status = 'Approved') = (transaction_id IS NOT NULL AND approved_try_equivalent IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "markers",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    issue_transaction_id = table.Column<Guid>(type: "uuid", nullable: true),
                    repaid_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    repayments_count = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_markers", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_markers_amount", "amount > 0");
                    table.CheckConstraint("ck_markers_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_markers_four_eyes", "decided_by IS NULL OR decided_by <> requested_by");
                    table.CheckConstraint("ck_markers_issue_transaction", "(status = 'Approved') = (issue_transaction_id IS NOT NULL)");
                    table.CheckConstraint("ck_markers_pending", "(status = 'Pending') = (decided_by IS NULL)");
                    table.CheckConstraint("ck_markers_repaid", "repaid_amount >= 0 AND repaid_amount <= amount AND repayments_count >= 0 AND (repaid_amount = 0) = (repayments_count = 0)");
                    table.CheckConstraint("ck_markers_repaid_status", "repaid_amount = 0 OR status = 'Approved'");
                    table.CheckConstraint("ck_markers_status", "status IN ('Pending','Approved','Rejected')");
                });

            migrationBuilder.CreateTable(
                name: "marker_repayments",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    marker_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instrument = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    outstanding_after = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marker_repayments", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_marker_repayments_amount", "amount > 0");
                    table.CheckConstraint("ck_marker_repayments_instrument", "instrument IN ('Cash','Chips')");
                    table.CheckConstraint("ck_marker_repayments_outstanding", "outstanding_after >= 0");
                    table.ForeignKey(
                        name: "fk_marker_repayments_player_account_transactions_tenant_id_tra",
                        columns: x => new { x.tenant_id, x.transaction_id },
                        principalSchema: "finance",
                        principalTable: "player_account_transactions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_marker_repayments_markers_tenant_id_marker_id",
                        columns: x => new { x.tenant_id, x.marker_id },
                        principalSchema: "finance",
                        principalTable: "markers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_player_account_transactions_kind",
                schema: "finance",
                table: "player_account_transactions",
                sql: "kind IN ('BuyIn','PlaqueExchange','HandResult','CashOut','Discount','MarkerIssue','MarkerRepayment','CryptoPurchase','ChipAdjustment')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_player_account_transactions_shift",
                schema: "finance",
                table: "player_account_transactions",
                sql: "(kind IN ('BuyIn','CashOut','MarkerIssue','MarkerRepayment','CryptoPurchase')) = (shift_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_crypto_purchases_tenant_id_network_tx_reference",
                schema: "finance",
                table: "crypto_purchases",
                columns: new[] { "tenant_id", "network", "tx_reference" },
                unique: true,
                filter: "tx_reference IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_crypto_purchases_tenant_id_player_id_requested_at",
                schema: "finance",
                table: "crypto_purchases",
                columns: new[] { "tenant_id", "player_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_crypto_purchases_tenant_id_requested_at_id",
                schema: "finance",
                table: "crypto_purchases",
                columns: new[] { "tenant_id", "requested_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_crypto_purchases_tenant_id_shift_id",
                schema: "finance",
                table: "crypto_purchases",
                columns: new[] { "tenant_id", "shift_id" });

            migrationBuilder.CreateIndex(
                name: "ix_marker_repayments_tenant_id_shift_id",
                schema: "finance",
                table: "marker_repayments",
                columns: new[] { "tenant_id", "shift_id" });

            // Bir defter işlemi en çok bir geri ödemeye bağlanır.
            migrationBuilder.CreateIndex(
                name: "ix_marker_repayments_tenant_id_transaction_id",
                schema: "finance",
                table: "marker_repayments",
                columns: new[] { "tenant_id", "transaction_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_markers_tenant_id_shift_id",
                schema: "finance",
                table: "markers",
                columns: new[] { "tenant_id", "shift_id" });

            migrationBuilder.CreateIndex(
                name: "ix_marker_repayments_tenant_id_marker_id",
                schema: "finance",
                table: "marker_repayments",
                columns: new[] { "tenant_id", "marker_id" });

            migrationBuilder.CreateIndex(
                name: "ix_markers_tenant_id_due_date",
                schema: "finance",
                table: "markers",
                columns: new[] { "tenant_id", "due_date" },
                filter: "status = 'Approved' AND repaid_amount < amount");

            migrationBuilder.CreateIndex(
                name: "ix_markers_tenant_id_player_id_requested_at",
                schema: "finance",
                table: "markers",
                columns: new[] { "tenant_id", "player_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_markers_tenant_id_requested_at_id",
                schema: "finance",
                table: "markers",
                columns: new[] { "tenant_id", "requested_at", "id" });

            // Marker ve kripto kuralları (Spec 018): değiştirilemezlik, vardiya/tesis, defter bağı ve geri ödeme toplamı.
            migrationBuilder.Sql(@"
CREATE TRIGGER markers_no_delete BEFORE DELETE ON finance.markers
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();
CREATE TRIGGER crypto_purchases_no_delete BEFORE DELETE ON finance.crypto_purchases
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();
CREATE TRIGGER marker_repayments_append_only BEFORE UPDATE OR DELETE ON finance.marker_repayments
FOR EACH ROW EXECUTE FUNCTION finance.reject_vault_record_mutation();

CREATE TRIGGER markers_shift BEFORE INSERT ON finance.markers
FOR EACH ROW EXECUTE FUNCTION finance.check_player_account_shift();
CREATE TRIGGER marker_repayments_shift BEFORE INSERT ON finance.marker_repayments
FOR EACH ROW EXECUTE FUNCTION finance.check_player_account_shift();
CREATE TRIGGER crypto_purchases_shift BEFORE INSERT ON finance.crypto_purchases
FOR EACH ROW EXECUTE FUNCTION finance.check_player_account_shift();

CREATE FUNCTION finance.guard_marker_update() RETURNS trigger AS $$
BEGIN
    IF ROW(NEW.tenant_id, NEW.id, NEW.player_id, NEW.shift_id, NEW.currency, NEW.amount, NEW.due_date, NEW.note,
           NEW.requested_at, NEW.requested_by, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM
       ROW(OLD.tenant_id, OLD.id, OLD.player_id, OLD.shift_id, OLD.currency, OLD.amount, OLD.due_date, OLD.note,
           OLD.requested_at, OLD.requested_by, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'markers: istek alanları değişmez';
    END IF;
    IF OLD.status = 'Pending' THEN
        IF NEW.status NOT IN ('Approved', 'Rejected') THEN
            RAISE EXCEPTION 'markers: yalnız Pending''den karara geçilebilir';
        END IF;
        IF NEW.repaid_amount <> 0 OR NEW.repayments_count <> 0 THEN
            RAISE EXCEPTION 'markers: onaysız marker''a geri ödeme yazılamaz';
        END IF;
    ELSIF OLD.status = 'Approved' THEN
        IF NEW.status <> 'Approved'
           OR ROW(NEW.decided_by, NEW.decided_at, NEW.decision_terminal, NEW.decision_reason_code, NEW.decision_correlation_id, NEW.issue_transaction_id)
              IS DISTINCT FROM
              ROW(OLD.decided_by, OLD.decided_at, OLD.decision_terminal, OLD.decision_reason_code, OLD.decision_correlation_id, OLD.issue_transaction_id) THEN
            RAISE EXCEPTION 'markers: karar verilmiş marker''da yalnız geri ödeme sayaçları değişir';
        END IF;
        IF NEW.repayments_count <= OLD.repayments_count OR NEW.repaid_amount <= OLD.repaid_amount THEN
            RAISE EXCEPTION 'markers: geri ödeme toplamı yalnız artabilir';
        END IF;
    ELSE
        RAISE EXCEPTION 'markers: karar verilmiş marker değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER markers_guard_update BEFORE UPDATE ON finance.markers
FOR EACH ROW EXECUTE FUNCTION finance.guard_marker_update();

CREATE FUNCTION finance.guard_crypto_purchase_update() RETURNS trigger AS $$
BEGIN
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'crypto_purchases: karar verilmiş kayıt değişmez';
    END IF;
    IF NEW.status NOT IN ('Approved', 'Rejected') THEN
        RAISE EXCEPTION 'crypto_purchases: yalnız Pending''den karara geçilebilir';
    END IF;
    IF ROW(NEW.tenant_id, NEW.id, NEW.player_id, NEW.shift_id, NEW.target, NEW.network, NEW.tx_reference, NEW.crypto_amount, NEW.rate,
           NEW.currency, NEW.amount, NEW.try_equivalent, NEW.requested_at, NEW.requested_by, NEW.terminal, NEW.reason_code, NEW.correlation_id)
       IS DISTINCT FROM
       ROW(OLD.tenant_id, OLD.id, OLD.player_id, OLD.shift_id, OLD.target, OLD.network, OLD.tx_reference, OLD.crypto_amount, OLD.rate,
           OLD.currency, OLD.amount, OLD.try_equivalent, OLD.requested_at, OLD.requested_by, OLD.terminal, OLD.reason_code, OLD.correlation_id) THEN
        RAISE EXCEPTION 'crypto_purchases: istek alanları değişmez';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER crypto_purchases_guard_update BEFORE UPDATE ON finance.crypto_purchases
FOR EACH ROW EXECUTE FUNCTION finance.guard_crypto_purchase_update();

-- Geri ödeme toplamı ve sayısı satırlarla tutar; onaylı marker/kripto kaydının defter işlemi vardır.
CREATE FUNCTION finance.check_marker_consistency() RETURNS trigger AS $$
DECLARE
    v_marker uuid;
    v_tenant uuid;
BEGIN
    IF TG_TABLE_NAME = 'marker_repayments' THEN
        v_marker := NEW.marker_id;
    ELSE
        v_marker := NEW.id;
    END IF;
    v_tenant := NEW.tenant_id;
    IF NOT EXISTS (
        SELECT 1 FROM finance.markers m
        WHERE m.tenant_id = v_tenant AND m.id = v_marker
          AND m.repaid_amount = COALESCE((SELECT SUM(r.amount) FROM finance.marker_repayments r WHERE r.tenant_id = v_tenant AND r.marker_id = v_marker), 0)
          AND m.repayments_count = (SELECT COUNT(*) FROM finance.marker_repayments r WHERE r.tenant_id = v_tenant AND r.marker_id = v_marker)
          AND (m.status <> 'Approved' OR EXISTS (
                SELECT 1 FROM finance.player_account_transactions t
                WHERE t.tenant_id = v_tenant AND t.id = m.issue_transaction_id AND t.kind = 'MarkerIssue' AND t.player_id = m.player_id AND t.amount = m.amount))
          AND (NOT EXISTS (SELECT 1 FROM finance.marker_repayments r WHERE r.tenant_id = v_tenant AND r.marker_id = v_marker) OR m.status = 'Approved')
          -- Her geri ödeme, aynı oyuncunun MarkerRepayment defter işlemine (tür, tutar, araç, para birimi, vardiya) eşleşmelidir.
          AND NOT EXISTS (
                SELECT 1 FROM finance.marker_repayments r
                WHERE r.tenant_id = v_tenant AND r.marker_id = v_marker
                  AND NOT EXISTS (
                        SELECT 1 FROM finance.player_account_transactions t
                        WHERE t.tenant_id = r.tenant_id AND t.id = r.transaction_id AND t.kind = 'MarkerRepayment' AND t.player_id = m.player_id
                          AND t.amount = r.amount AND t.instrument = r.instrument AND t.currency = m.currency AND t.shift_id = r.shift_id))) THEN
        RAISE EXCEPTION 'Marker tutarsız: geri ödeme toplamı, sayaç veya defter işlemi uyuşmuyor: %', v_marker;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER markers_consistency AFTER INSERT OR UPDATE ON finance.markers
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_marker_consistency();
CREATE CONSTRAINT TRIGGER marker_repayments_consistency AFTER INSERT ON finance.marker_repayments
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_marker_consistency();

CREATE FUNCTION finance.check_crypto_purchase_transaction() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'Approved' AND NOT EXISTS (
        SELECT 1 FROM finance.player_account_transactions t
        WHERE t.tenant_id = NEW.tenant_id AND t.id = NEW.transaction_id AND t.kind = 'CryptoPurchase'
          AND t.player_id = NEW.player_id AND t.amount = NEW.amount AND t.currency = NEW.currency AND t.instrument = NEW.target) THEN
        RAISE EXCEPTION 'Onaylı kripto kaydının defter işlemi yok veya uyuşmuyor: %', NEW.id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER crypto_purchases_has_transaction AFTER INSERT OR UPDATE ON finance.crypto_purchases
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_crypto_purchase_transaction();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri alınamaz durum: marker/kripto kaydı veya bunların defter işlemleri varsa Down veri kaybettirir veya kind CHECK'ini ihlal eder (ADR-0007: değer kaydı silinmez).
            migrationBuilder.Sql(@"
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM finance.markers) OR EXISTS (SELECT 1 FROM finance.crypto_purchases)
       OR EXISTS (SELECT 1 FROM finance.player_account_transactions WHERE kind IN ('MarkerIssue','MarkerRepayment','CryptoPurchase','ChipAdjustment')) THEN
        RAISE EXCEPTION 'AddMarkersAndCrypto geri alınamaz: marker/kripto kayıtları veya defter işlemleri var (değer kaydı silinmez).';
    END IF;
END $$;");

            // Önce tablolar (tetikleyicileri onlarla düşer), sonra işlevler.
            migrationBuilder.DropTable(
                name: "crypto_purchases",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "marker_repayments",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "markers",
                schema: "finance");

            migrationBuilder.Sql(@"
DROP FUNCTION IF EXISTS finance.check_crypto_purchase_transaction();
DROP FUNCTION IF EXISTS finance.check_marker_consistency();
DROP FUNCTION IF EXISTS finance.guard_crypto_purchase_update();
DROP FUNCTION IF EXISTS finance.guard_marker_update();");

            migrationBuilder.DropCheckConstraint(
                name: "ck_player_account_transactions_kind",
                schema: "finance",
                table: "player_account_transactions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_player_account_transactions_shift",
                schema: "finance",
                table: "player_account_transactions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_player_account_transactions_kind",
                schema: "finance",
                table: "player_account_transactions",
                sql: "kind IN ('BuyIn','PlaqueExchange','HandResult','CashOut','Discount')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_player_account_transactions_shift",
                schema: "finance",
                table: "player_account_transactions",
                sql: "(kind IN ('BuyIn','CashOut')) = (shift_id IS NOT NULL)");
        }
    }
}
