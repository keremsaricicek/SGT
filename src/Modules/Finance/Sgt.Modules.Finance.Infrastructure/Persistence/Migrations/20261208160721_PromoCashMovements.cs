using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromoCashMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "promo_cash_movements",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tournament_id = table.Column<Guid>(type: "uuid", nullable: true),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    try_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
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
                    table.PrimaryKey("pk_promo_cash_movements", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_promo_cash_movements_applied_value", "status = 'Rejected' OR (amount > 0 AND amount <= 10000000 AND currency IN ('TRY','EUR','GBP','USD'))");
                    table.CheckConstraint("ck_promo_cash_movements_flow", "(status = 'Pending' AND resolved_at IS NULL AND shift_id IS NULL AND error_code IS NULL AND kind <> 'FreePlay') OR (status = 'Applied' AND resolved_at IS NOT NULL AND error_code IS NULL AND ((kind = 'FreePlay' AND shift_id IS NULL) OR (kind <> 'FreePlay' AND shift_id IS NOT NULL))) OR (status = 'Rejected' AND error_code IS NOT NULL AND shift_id IS NULL)");
                    table.CheckConstraint("ck_promo_cash_movements_kind", "kind IN ('EntryFee','EntryFeeRefund','Prize','FreePlay') AND (kind <> 'FreePlay' OR (tournament_id IS NULL AND (status = 'Rejected' OR try_amount > 0))) AND (kind = 'FreePlay' OR try_amount IS NULL)");
                    table.CheckConstraint("ck_promo_cash_movements_status", "status IN ('Pending','Applied','Rejected')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_promo_cash_movements_tenant_id_kind_source_id",
                schema: "finance",
                table: "promo_cash_movements",
                columns: new[] { "tenant_id", "kind", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_promo_cash_movements_tenant_id_status_received_at",
                schema: "finance",
                table: "promo_cash_movements",
                columns: new[] { "tenant_id", "status", "received_at" });

            // Kayıt silinmez; yalnız Pending'den Applied'a TEK yönlü karar alanları yazılabilir. FreePlay dışındaki Applied kaydın vardiyasında aynı kimlikli, türe uygun çekmece işlemi bulunur.
            migrationBuilder.Sql(@"
CREATE FUNCTION finance.guard_promo_cash_movements() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'promo_cash_movements kaydı silinemez.';
    END IF;
    IF OLD.status <> 'Pending' OR NEW.status <> 'Applied' THEN
        RAISE EXCEPTION 'promo_cash_movements yalnız Pending''den Applied''a geçebilir (tek yönlü).';
    END IF;
    IF (NEW.tenant_id, NEW.id, NEW.kind, NEW.source_id, NEW.tournament_id, NEW.player_id, NEW.currency, NEW.amount, NEW.try_amount, NEW.actor_id, NEW.terminal,
        NEW.reason_code, NEW.correlation_id, NEW.occurred_at, NEW.received_at, NEW.error_code) IS DISTINCT FROM
       (OLD.tenant_id, OLD.id, OLD.kind, OLD.source_id, OLD.tournament_id, OLD.player_id, OLD.currency, OLD.amount, OLD.try_amount, OLD.actor_id, OLD.terminal,
        OLD.reason_code, OLD.correlation_id, OLD.occurred_at, OLD.received_at, OLD.error_code) THEN
        RAISE EXCEPTION 'promo_cash_movements asıl alanları değişmez.';
    END IF;
    IF NEW.kind IN ('EntryFeeRefund', 'Prize') AND NEW.resolved_by = NEW.actor_id THEN
        RAISE EXCEPTION 'Nakit çıkışını olayı başlatan kullanıcı uygulayamaz (dört göz).';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER promo_cash_movements_guard BEFORE UPDATE OR DELETE ON finance.promo_cash_movements
FOR EACH ROW EXECUTE FUNCTION finance.guard_promo_cash_movements();

CREATE FUNCTION finance.check_promo_cash_transaction() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status = 'Applied' AND NEW.kind <> 'FreePlay' AND NOT EXISTS (
        SELECT 1 FROM finance.cage_transactions t
        WHERE t.tenant_id = NEW.tenant_id AND t.id = NEW.id AND t.shift_id = NEW.shift_id
          AND t.type = CASE NEW.kind WHEN 'EntryFee' THEN 'TournamentEntryFee' WHEN 'EntryFeeRefund' THEN 'TournamentEntryRefund' ELSE 'TournamentPrizePayout' END
          AND t.currency = NEW.currency AND t.amount = NEW.amount) THEN
        RAISE EXCEPTION 'Uygulanmış promosyon nakit hareketinin çekmece işlemi yok veya uyuşmuyor: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER promo_cash_movements_has_transaction AFTER INSERT OR UPDATE ON finance.promo_cash_movements
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_promo_cash_transaction();

-- Ters yön: turnuva türündeki her çekmece hareketi, eşleşen Uygulanmış kayıt olmadan yazılamaz (çifte/sahte giriş-çıkış).
CREATE FUNCTION finance.check_cage_promo_cash_record() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.type IN ('TournamentEntryFee', 'TournamentEntryRefund', 'TournamentPrizePayout') AND NOT EXISTS (
        SELECT 1 FROM finance.promo_cash_movements m
        WHERE m.tenant_id = NEW.tenant_id AND m.id = NEW.id AND m.status = 'Applied' AND m.shift_id = NEW.shift_id
          AND m.kind = CASE NEW.type WHEN 'TournamentEntryFee' THEN 'EntryFee' WHEN 'TournamentEntryRefund' THEN 'EntryFeeRefund' ELSE 'Prize' END
          AND m.currency = NEW.currency AND m.amount = NEW.amount) THEN
        RAISE EXCEPTION 'Turnuva nakit çekmece hareketinin eşleşen uygulanmış kaydı yok: %', NEW.id;
    END IF;
    RETURN NULL;
END $$;
CREATE CONSTRAINT TRIGGER cage_transactions_promo_cash_record AFTER INSERT ON finance.cage_transactions
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_cage_promo_cash_record();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Kayıt (denetim kanıtı) varken geri dönülmez; silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.promo_cash_movements) THEN
        RAISE EXCEPTION 'Promosyon nakit hareket kaydı var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS cage_transactions_promo_cash_record ON finance.cage_transactions;
DROP FUNCTION IF EXISTS finance.check_cage_promo_cash_record();
DROP TRIGGER IF EXISTS promo_cash_movements_has_transaction ON finance.promo_cash_movements;
DROP FUNCTION IF EXISTS finance.check_promo_cash_transaction();
DROP TRIGGER IF EXISTS promo_cash_movements_guard ON finance.promo_cash_movements;
DROP FUNCTION IF EXISTS finance.guard_promo_cash_movements();");

            migrationBuilder.DropTable(
                name: "promo_cash_movements",
                schema: "finance");
        }
    }
}
