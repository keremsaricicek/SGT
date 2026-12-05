using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HotelCashMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hotel_cash_movements",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    folio_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_deposit = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("pk_hotel_cash_movements", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_hotel_cash_movements_applied_value", "status = 'Rejected' OR (amount > 0 AND currency IN ('TRY','EUR','GBP','USD'))");
                    table.CheckConstraint("ck_hotel_cash_movements_flow", "(status = 'Applied') = (shift_id IS NOT NULL AND resolved_at IS NOT NULL) AND (status = 'Rejected') = (error_code IS NOT NULL) AND (status <> 'Pending' OR resolved_at IS NULL)");
                    table.CheckConstraint("ck_hotel_cash_movements_kind", "kind IN ('Receipt','Refund') AND (kind = 'Receipt' OR is_deposit = false)");
                    table.CheckConstraint("ck_hotel_cash_movements_status", "status IN ('Pending','Applied','Rejected')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_hotel_cash_movements_tenant_id_kind_source_id",
                schema: "finance",
                table: "hotel_cash_movements",
                columns: new[] { "tenant_id", "kind", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_hotel_cash_movements_tenant_id_status_received_at",
                schema: "finance",
                table: "hotel_cash_movements",
                columns: new[] { "tenant_id", "status", "received_at" });

            // Kayıt silinmez; yalnız Pending'den Applied'a TEK yönlü karar alanları yazılabilir. Applied kaydın vardiyasında aynı kimlikli, türe uygun çekmece işlemi bulunur.
            migrationBuilder.Sql(@"
CREATE FUNCTION finance.guard_hotel_cash_movements() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'hotel_cash_movements kaydı silinemez.';
    END IF;
    IF OLD.status <> 'Pending' OR NEW.status <> 'Applied' THEN
        RAISE EXCEPTION 'hotel_cash_movements yalnız Pending''den Applied''a geçebilir (tek yönlü).';
    END IF;
    IF (NEW.tenant_id, NEW.id, NEW.kind, NEW.source_id, NEW.folio_id, NEW.is_deposit, NEW.currency, NEW.amount, NEW.actor_id, NEW.terminal, NEW.reason_code,
        NEW.correlation_id, NEW.occurred_at, NEW.received_at, NEW.error_code) IS DISTINCT FROM
       (OLD.tenant_id, OLD.id, OLD.kind, OLD.source_id, OLD.folio_id, OLD.is_deposit, OLD.currency, OLD.amount, OLD.actor_id, OLD.terminal, OLD.reason_code,
        OLD.correlation_id, OLD.occurred_at, OLD.received_at, OLD.error_code) THEN
        RAISE EXCEPTION 'hotel_cash_movements asıl alanları değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER hotel_cash_movements_guard BEFORE UPDATE OR DELETE ON finance.hotel_cash_movements
FOR EACH ROW EXECUTE FUNCTION finance.guard_hotel_cash_movements();

CREATE FUNCTION finance.check_hotel_cash_transaction() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status = 'Applied' AND NOT EXISTS (
        SELECT 1 FROM finance.cage_transactions t
        WHERE t.tenant_id = NEW.tenant_id AND t.id = NEW.id AND t.shift_id = NEW.shift_id
          AND t.type = CASE NEW.kind WHEN 'Receipt' THEN 'HotelCashReceipt' ELSE 'HotelCashRefund' END
          AND t.currency = NEW.currency AND t.amount = NEW.amount) THEN
        RAISE EXCEPTION 'Uygulanmış otel nakit hareketinin çekmece işlemi yok veya uyuşmuyor: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER hotel_cash_movements_has_transaction AFTER INSERT OR UPDATE ON finance.hotel_cash_movements
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_hotel_cash_transaction();

-- Ters yön: HotelCash türündeki her çekmece hareketi, eşleşen Uygulanmış otel kaydı olmadan yazılamaz (çifte/sahte giriş-çıkış).
CREATE FUNCTION finance.check_cage_hotel_cash_record() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.type IN ('HotelCashReceipt', 'HotelCashRefund') AND NOT EXISTS (
        SELECT 1 FROM finance.hotel_cash_movements m
        WHERE m.tenant_id = NEW.tenant_id AND m.id = NEW.id AND m.status = 'Applied' AND m.shift_id = NEW.shift_id
          AND m.kind = CASE NEW.type WHEN 'HotelCashReceipt' THEN 'Receipt' ELSE 'Refund' END
          AND m.currency = NEW.currency AND m.amount = NEW.amount) THEN
        RAISE EXCEPTION 'Otel nakit çekmece hareketinin eşleşen uygulanmış kaydı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER cage_transactions_hotel_cash_record AFTER INSERT ON finance.cage_transactions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_cage_hotel_cash_record();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Otel nakit kaydı (denetim kanıtı) varken geri dönülmez; silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.hotel_cash_movements) THEN
        RAISE EXCEPTION 'Otel nakit hareket kaydı var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS cage_transactions_hotel_cash_record ON finance.cage_transactions;
DROP FUNCTION IF EXISTS finance.check_cage_hotel_cash_record();
DROP TRIGGER IF EXISTS hotel_cash_movements_has_transaction ON finance.hotel_cash_movements;
DROP FUNCTION IF EXISTS finance.check_hotel_cash_transaction();
DROP TRIGGER IF EXISTS hotel_cash_movements_guard ON finance.hotel_cash_movements;
DROP FUNCTION IF EXISTS finance.guard_hotel_cash_movements();");

            migrationBuilder.DropTable(
                name: "hotel_cash_movements",
                schema: "finance");
        }
    }
}
