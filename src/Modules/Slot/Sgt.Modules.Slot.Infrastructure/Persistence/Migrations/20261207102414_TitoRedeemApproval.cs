using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TitoRedeemApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_tito_tickets_status",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "redeem_decided_at",
                schema: "slot",
                table: "tito_tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "redeem_decided_by",
                schema: "slot",
                table: "tito_tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "redeem_decided_correlation_id",
                schema: "slot",
                table: "tito_tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "redeem_decided_reason_code",
                schema: "slot",
                table: "tito_tickets",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "redeem_decided_terminal",
                schema: "slot",
                table: "tito_tickets",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "redeem_decision",
                schema: "slot",
                table: "tito_tickets",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_tito_tickets_redeem_four_eyes",
                schema: "slot",
                table: "tito_tickets",
                sql: "redeem_decided_by IS NULL OR (redeem_decided_by <> redeem_by AND redeem_decided_by <> issued_by)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tito_tickets_redeem_not_issuer",
                schema: "slot",
                table: "tito_tickets",
                sql: "redeem_by IS NULL OR redeem_by <> issued_by");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tito_tickets_status",
                schema: "slot",
                table: "tito_tickets",
                sql: "status IN ('Issued','VoidPending','Voided','RedeemApproval','RedeemPending','Redeemed','RedeemedAtMachine','Expired')");

            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION slot.guard_tito_tickets() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'tito_tickets kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.validation_number IS DISTINCT FROM OLD.validation_number
       OR NEW.asset_number IS DISTINCT FROM OLD.asset_number OR NEW.currency IS DISTINCT FROM OLD.currency OR NEW.amount IS DISTINCT FROM OLD.amount
       OR NEW.issued_at IS DISTINCT FROM OLD.issued_at OR NEW.expires_at IS DISTINCT FROM OLD.expires_at OR NEW.issued_by IS DISTINCT FROM OLD.issued_by THEN
        RAISE EXCEPTION 'tito_tickets asıl alanları değişmez.';
    END IF;
    IF NEW.status IS DISTINCT FROM OLD.status AND NOT (
        (OLD.status = 'Issued' AND NEW.status IN ('RedeemApproval','RedeemPending','VoidPending','RedeemedAtMachine','Expired'))
        OR (OLD.status = 'RedeemApproval' AND NEW.status IN ('RedeemPending','Issued'))
        OR (OLD.status = 'RedeemPending' AND NEW.status = 'Redeemed')
        OR (OLD.status = 'VoidPending' AND NEW.status IN ('Voided','Issued'))) THEN
        RAISE EXCEPTION 'tito_tickets durum geçişi geçersiz: % -> %', OLD.status, NEW.status;
    END IF;
    IF NEW.status IS DISTINCT FROM OLD.status AND NEW.status = 'RedeemPending' AND NEW.amount > 5000 AND NOT (OLD.status = 'RedeemApproval' AND NEW.redeem_decision = 'Approved') THEN
        RAISE EXCEPTION 'tito_tickets eşik üstü bilet onaysız ödemeye açılamaz.';
    END IF;
    IF OLD.void_requested_by IS NOT NULL AND NEW.void_requested_by IS DISTINCT FROM OLD.void_requested_by THEN
        RAISE EXCEPTION 'tito_tickets iptal isteği değişmez.';
    END IF;
    IF OLD.void_decided_by IS NOT NULL AND (NEW.void_decided_by IS DISTINCT FROM OLD.void_decided_by OR NEW.void_decided_at IS DISTINCT FROM OLD.void_decided_at) THEN
        RAISE EXCEPTION 'tito_tickets iptal kararı değişmez.';
    END IF;
    RETURN NEW;
END $$;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_tito_tickets_redeem_four_eyes",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tito_tickets_redeem_not_issuer",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tito_tickets_status",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropColumn(
                name: "redeem_decided_at",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropColumn(
                name: "redeem_decided_by",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropColumn(
                name: "redeem_decided_correlation_id",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropColumn(
                name: "redeem_decided_reason_code",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropColumn(
                name: "redeem_decided_terminal",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.DropColumn(
                name: "redeem_decision",
                schema: "slot",
                table: "tito_tickets");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tito_tickets_status",
                schema: "slot",
                table: "tito_tickets",
                sql: "status IN ('Issued','VoidPending','Voided','RedeemPending','Redeemed','RedeemedAtMachine','Expired')");
        }
    }
}
