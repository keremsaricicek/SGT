using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FbCashReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fb_cash_receipts",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tab_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resolved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    resolved_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    resolved_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fb_cash_receipts", x => new { x.tenant_id, x.payment_id });
                    table.CheckConstraint("ck_fb_cash_receipts_applied_value", "status <> 'Applied' OR (amount > 0 AND currency IN ('TRY','EUR','GBP','USD'))");
                    table.CheckConstraint("ck_fb_cash_receipts_flow", "(status = 'Applied') = (shift_id IS NOT NULL AND resolved_at IS NOT NULL) AND (status = 'Rejected') = (error_code IS NOT NULL) AND (status <> 'Pending' OR resolved_at IS NULL)");
                    table.CheckConstraint("ck_fb_cash_receipts_status", "status IN ('Pending','Applied','Rejected')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_fb_cash_receipts_tenant_id_status_received_at",
                schema: "finance",
                table: "fb_cash_receipts",
                columns: new[] { "tenant_id", "status", "received_at" });

            // Kayıt silinmez; yalnız Pending'den Applied'a TEK yönlü karar alanları (durum, vardiya, çözümleme denetimi) yazılabilir.
                        migrationBuilder.Sql(@"
CREATE FUNCTION finance.guard_fb_cash_receipts() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'fb_cash_receipts kaydı silinemez.';
    END IF;
    IF OLD.status <> 'Pending' OR NEW.status <> 'Applied' THEN
        RAISE EXCEPTION 'fb_cash_receipts yalnız Pending''den Applied''a geçebilir (tek yönlü).';
    END IF;
    IF (NEW.tenant_id, NEW.payment_id, NEW.tab_id, NEW.currency, NEW.amount, NEW.actor_id, NEW.terminal, NEW.reason_code,
        NEW.correlation_id, NEW.occurred_at, NEW.received_at, NEW.error_code) IS DISTINCT FROM
       (OLD.tenant_id, OLD.payment_id, OLD.tab_id, OLD.currency, OLD.amount, OLD.actor_id, OLD.terminal, OLD.reason_code,
        OLD.correlation_id, OLD.occurred_at, OLD.received_at, OLD.error_code) THEN
        RAISE EXCEPTION 'fb_cash_receipts asıl alanları değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER fb_cash_receipts_guard BEFORE UPDATE OR DELETE ON finance.fb_cash_receipts
FOR EACH ROW EXECUTE FUNCTION finance.guard_fb_cash_receipts();

-- Applied kaydın vardiyasında aynı kimlikli FbCashReceipt çekmece işlemi (aynı tutar ve para birimi) bulunur; işlem ve kayıt aynı commit'te yazılır (ertelenmiş).
CREATE FUNCTION finance.check_fb_cash_receipt_transaction() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status = 'Applied' AND NOT EXISTS (
        SELECT 1 FROM finance.cage_transactions t
        WHERE t.tenant_id = NEW.tenant_id AND t.id = NEW.payment_id AND t.type = 'FbCashReceipt' AND t.shift_id = NEW.shift_id
          AND t.currency = NEW.currency AND t.amount = NEW.amount) THEN
        RAISE EXCEPTION 'Uygulanmış F&B nakit kaydının çekmece işlemi yok veya uyuşmuyor: %', NEW.payment_id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER fb_cash_receipts_has_transaction AFTER INSERT OR UPDATE ON finance.fb_cash_receipts
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_fb_cash_receipt_transaction();

-- Ters yön: FbCashReceipt türündeki her çekmece hareketi, eşleşen Uygulanmış tahsilat kaydı olmadan yazılamaz (çifte giriş).
CREATE FUNCTION finance.check_cage_fb_cash_record() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.type = 'FbCashReceipt' AND NOT EXISTS (
        SELECT 1 FROM finance.fb_cash_receipts r
        WHERE r.tenant_id = NEW.tenant_id AND r.payment_id = NEW.id AND r.status = 'Applied'
          AND r.shift_id = NEW.shift_id AND r.currency = NEW.currency AND r.amount = NEW.amount) THEN
        RAISE EXCEPTION 'FbCashReceipt çekmece hareketinin eşleşen uygulanmış tahsilat kaydı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER cage_transactions_fb_cash_record AFTER INSERT ON finance.cage_transactions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_cage_fb_cash_record();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bekleyen/uygulanmış/reddedilmiş F&B nakit kaydı (denetim kanıtı) varken geri dönülmez; silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.fb_cash_receipts) THEN
        RAISE EXCEPTION 'F&B nakit tahsilat kaydı var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS cage_transactions_fb_cash_record ON finance.cage_transactions;
DROP FUNCTION IF EXISTS finance.check_cage_fb_cash_record();
DROP TRIGGER IF EXISTS fb_cash_receipts_has_transaction ON finance.fb_cash_receipts;
DROP FUNCTION IF EXISTS finance.check_fb_cash_receipt_transaction();
DROP TRIGGER IF EXISTS fb_cash_receipts_guard ON finance.fb_cash_receipts;
DROP FUNCTION IF EXISTS finance.guard_fb_cash_receipts();");

            migrationBuilder.DropTable(
                name: "fb_cash_receipts",
                schema: "finance");
        }
    }
}
