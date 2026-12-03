using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashCompPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_comp_payouts_status",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paid_at",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "paid_by",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "paid_correlation_id",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paid_reason_code",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paid_terminal",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "paid_transaction_id",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "request_correlation_id",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "request_reason_code",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "request_terminal",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "requested_at",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "requested_by",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "shift_id",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "ix_cash_comp_payouts_tenant_id_paid_transaction_id",
                schema: "finance",
                table: "cash_comp_payouts",
                columns: new[] { "tenant_id", "paid_transaction_id" },
                unique: true,
                filter: "paid_transaction_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_cash_comp_payouts_tenant_id_requested_by_paid_at",
                schema: "finance",
                table: "cash_comp_payouts",
                columns: new[] { "tenant_id", "requested_by", "paid_at" },
                filter: "status = 'Paid'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_comp_payouts_flow",
                schema: "finance",
                table: "cash_comp_payouts",
                sql: "(status = 'Pending') = (requested_by IS NULL) AND (status = 'Paid') = (paid_by IS NOT NULL AND paid_transaction_id IS NOT NULL AND paid_at IS NOT NULL) AND (status = 'Pending') = (shift_id IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_comp_payouts_status",
                schema: "finance",
                table: "cash_comp_payouts",
                sql: "status IN ('Pending','AwaitingApproval','Paid')");

            // Ödeme geçişi: değer alanları değişmez; yalnız Pending → AwaitingApproval/Paid ve AwaitingApproval → Pending/Paid; Paid ve silme yasak.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION finance.reject_cash_comp_payout_mutation() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'finance.cash_comp_payouts append-only: DELETE yasak';
    END IF;
    IF OLD.status = 'Paid' THEN
        RAISE EXCEPTION 'finance.cash_comp_payouts: ödenmiş kayıt değişmez';
    END IF;
    IF (NEW.tenant_id, NEW.comp_id, NEW.player_id, NEW.kind, NEW.currency, NEW.amount, NEW.try_rate, NEW.try_amount, NEW.approved_by,
        NEW.actor_id, NEW.terminal, NEW.reason_code, NEW.correlation_id, NEW.granted_at, NEW.received_at)
       IS DISTINCT FROM
       (OLD.tenant_id, OLD.comp_id, OLD.player_id, OLD.kind, OLD.currency, OLD.amount, OLD.try_rate, OLD.try_amount, OLD.approved_by,
        OLD.actor_id, OLD.terminal, OLD.reason_code, OLD.correlation_id, OLD.granted_at, OLD.received_at) THEN
        RAISE EXCEPTION 'finance.cash_comp_payouts: değer alanları değişmez';
    END IF;
    IF NOT ((OLD.status = 'Pending' AND NEW.status IN ('AwaitingApproval', 'Paid'))
         OR (OLD.status = 'AwaitingApproval' AND NEW.status IN ('Pending', 'Paid'))) THEN
        RAISE EXCEPTION 'finance.cash_comp_payouts: geçersiz durum geçişi % -> %', OLD.status, NEW.status;
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

-- Ödendi kaydının çekmece defter işlemi vardır: aynı oyuncu, tutar, para birimi ve vardiya; tür CashCompPayout.
CREATE FUNCTION finance.check_cash_comp_payout_transaction() RETURNS trigger AS $$
BEGIN
    IF NEW.status = 'Paid' AND NOT EXISTS (
        SELECT 1 FROM finance.cage_transactions t
        WHERE t.tenant_id = NEW.tenant_id AND t.id = NEW.paid_transaction_id AND t.type = 'CashCompPayout'
          AND t.player_id = NEW.player_id AND t.amount = NEW.amount AND t.currency = NEW.currency AND t.shift_id = NEW.shift_id) THEN
        RAISE EXCEPTION 'Ödenmiş nakit comp kaydının çekmece işlemi yok veya uyuşmuyor: %', NEW.comp_id;
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

CREATE CONSTRAINT TRIGGER cash_comp_payouts_has_transaction AFTER UPDATE ON finance.cash_comp_payouts
DEFERRABLE INITIALLY DEFERRED
FOR EACH ROW EXECUTE FUNCTION finance.check_cash_comp_payout_transaction();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Ödeme akışı verisi varken geri dönülmez (değer kaydı silinmez/gizlenmez).
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.cash_comp_payouts WHERE status <> 'Pending') THEN
        RAISE EXCEPTION 'Onay bekleyen veya ödenmiş nakit comp kaydı var; geri dönüş yapılamaz.';
    END IF;
END $$;
DROP TRIGGER IF EXISTS cash_comp_payouts_has_transaction ON finance.cash_comp_payouts;
DROP FUNCTION IF EXISTS finance.check_cash_comp_payout_transaction();
CREATE OR REPLACE FUNCTION finance.reject_cash_comp_payout_mutation() RETURNS trigger AS $f$
BEGIN
    RAISE EXCEPTION 'finance.cash_comp_payouts append-only: % yasak', TG_OP;
END;
$f$ LANGUAGE plpgsql;");

            migrationBuilder.DropIndex(
                name: "ix_cash_comp_payouts_tenant_id_paid_transaction_id",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropIndex(
                name: "ix_cash_comp_payouts_tenant_id_requested_by_paid_at",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_comp_payouts_flow",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cash_comp_payouts_status",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "paid_at",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "paid_by",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "paid_correlation_id",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "paid_reason_code",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "paid_terminal",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "paid_transaction_id",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "request_correlation_id",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "request_reason_code",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "request_terminal",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "requested_at",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "requested_by",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "shift_id",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "finance",
                table: "cash_comp_payouts");

            migrationBuilder.AlterColumn<string>(
                name: "status",
                schema: "finance",
                table: "cash_comp_payouts",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddCheckConstraint(
                name: "ck_cash_comp_payouts_status",
                schema: "finance",
                table: "cash_comp_payouts",
                sql: "status IN ('Pending')");
        }
    }
}
