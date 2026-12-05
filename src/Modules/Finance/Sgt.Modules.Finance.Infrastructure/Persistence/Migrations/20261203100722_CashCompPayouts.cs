using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CashCompPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cash_comp_payouts",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    comp_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    try_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    try_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cash_comp_payouts", x => new { x.tenant_id, x.comp_id });
                    table.CheckConstraint("ck_cash_comp_payouts_amount", "amount > 0 AND try_amount > 0 AND try_rate > 0 AND try_amount = round(amount * try_rate, 2)");
                    table.CheckConstraint("ck_cash_comp_payouts_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_cash_comp_payouts_kind", "kind IN ('Cashback','Cash')");
                    table.CheckConstraint("ck_cash_comp_payouts_status", "status IN ('Pending')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_cash_comp_payouts_tenant_id_status_granted_at",
                schema: "finance",
                table: "cash_comp_payouts",
                columns: new[] { "tenant_id", "status", "granted_at" });

            // Bekleyen ödeme kaydı değişmez ve silinmez; ödendi geçişi sonraki işte bu tetikleyiciyi bilinçli genişletir.
            migrationBuilder.Sql(@"
CREATE FUNCTION finance.reject_cash_comp_payout_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION 'finance.cash_comp_payouts append-only: % yasak', TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER cash_comp_payouts_append_only BEFORE UPDATE OR DELETE ON finance.cash_comp_payouts
FOR EACH ROW EXECUTE FUNCTION finance.reject_cash_comp_payout_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not: kayıtlı bekleyen nakit comp ödemeleri düşer; geri dönüşte önce dışa aktarın (ödenmemiş yükümlülük bilgisi kaybolur).
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS cash_comp_payouts_append_only ON finance.cash_comp_payouts; DROP FUNCTION IF EXISTS finance.reject_cash_comp_payout_mutation();");
            migrationBuilder.DropTable(
                name: "cash_comp_payouts",
                schema: "finance");
        }
    }
}
