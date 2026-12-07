using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Slot.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TitoTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tito_tickets",
                schema: "slot",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    validation_number = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    asset_number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    issued_by = table.Column<Guid>(type: "uuid", nullable: false),
                    issue_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    issue_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    issue_correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    redeem_by = table.Column<Guid>(type: "uuid", nullable: true),
                    redeem_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    redeem_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    redeem_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    redeem_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    machine_asset = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    machine_redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    void_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    void_requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                    void_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    void_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    void_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    void_decision = table.Column<string>(type: "text", nullable: true),
                    void_decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    void_decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    void_decided_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    void_decided_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    void_decided_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    expired_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tito_tickets", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tito_tickets_amount", "amount > 0 AND expires_at > issued_at");
                    table.CheckConstraint("ck_tito_tickets_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_tito_tickets_state_fields", "(status = 'Redeemed') = (paid_at IS NOT NULL) AND (status = 'RedeemedAtMachine') = (machine_asset IS NOT NULL) AND (status = 'Expired') = (expired_at IS NOT NULL)");
                    table.CheckConstraint("ck_tito_tickets_status", "status IN ('Issued','VoidPending','Voided','RedeemPending','Redeemed','RedeemedAtMachine','Expired')");
                    table.CheckConstraint("ck_tito_tickets_validation", "validation_number ~ '^[0-9]{8,24}$'");
                    table.CheckConstraint("ck_tito_tickets_void_four_eyes", "void_decided_by IS NULL OR void_decided_by <> void_requested_by");
                });

            migrationBuilder.CreateIndex(
                name: "ix_tito_tickets_tenant_id_status_expires_at",
                schema: "slot",
                table: "tito_tickets",
                columns: new[] { "tenant_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tito_tickets_tenant_id_status_issued_at",
                schema: "slot",
                table: "tito_tickets",
                columns: new[] { "tenant_id", "status", "issued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_tito_tickets_tenant_id_validation_number",
                schema: "slot",
                table: "tito_tickets",
                columns: new[] { "tenant_id", "validation_number" },
                unique: true);

            migrationBuilder.Sql(@"
CREATE FUNCTION slot.guard_tito_tickets() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'tito_tickets kaydı silinemez.'; END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.validation_number IS DISTINCT FROM OLD.validation_number
       OR NEW.asset_number IS DISTINCT FROM OLD.asset_number OR NEW.currency IS DISTINCT FROM OLD.currency OR NEW.amount IS DISTINCT FROM OLD.amount
       OR NEW.issued_at IS DISTINCT FROM OLD.issued_at OR NEW.expires_at IS DISTINCT FROM OLD.expires_at OR NEW.issued_by IS DISTINCT FROM OLD.issued_by THEN
        RAISE EXCEPTION 'tito_tickets asıl alanları değişmez.';
    END IF;
    IF NEW.status IS DISTINCT FROM OLD.status AND NOT (
        (OLD.status = 'Issued' AND NEW.status IN ('RedeemPending','VoidPending','RedeemedAtMachine','Expired'))
        OR (OLD.status = 'RedeemPending' AND NEW.status = 'Redeemed')
        OR (OLD.status = 'VoidPending' AND NEW.status IN ('Voided','Issued'))) THEN
        RAISE EXCEPTION 'tito_tickets durum geçişi geçersiz: % -> %', OLD.status, NEW.status;
    END IF;
    IF OLD.void_requested_by IS NOT NULL AND NEW.void_requested_by IS DISTINCT FROM OLD.void_requested_by THEN
        RAISE EXCEPTION 'tito_tickets iptal isteği değişmez.';
    END IF;
    IF OLD.void_decided_by IS NOT NULL AND (NEW.void_decided_by IS DISTINCT FROM OLD.void_decided_by OR NEW.void_decided_at IS DISTINCT FROM OLD.void_decided_at) THEN
        RAISE EXCEPTION 'tito_tickets iptal kararı değişmez.';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER tito_tickets_guard BEFORE UPDATE OR DELETE ON slot.tito_tickets FOR EACH ROW EXECUTE FUNCTION slot.guard_tito_tickets();
CREATE TRIGGER tito_tickets_no_truncate BEFORE TRUNCATE ON slot.tito_tickets FOR EACH STATEMENT EXECUTE FUNCTION slot.reject_value_record_mutation();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tito_tickets",
                schema: "slot");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS slot.guard_tito_tickets();");
        }
    }
}
