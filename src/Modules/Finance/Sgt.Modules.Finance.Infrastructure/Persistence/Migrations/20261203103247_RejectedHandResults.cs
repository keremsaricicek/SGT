using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RejectedHandResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rejected_hand_results",
                schema: "finance",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    chip_delta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    error_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rejected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rejected_hand_results", x => new { x.tenant_id, x.request_id });
                    table.CheckConstraint("ck_rejected_hand_results_currency", "currency IN ('TRY','EUR','GBP','USD')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_rejected_hand_results_tenant_id_rejected_at",
                schema: "finance",
                table: "rejected_hand_results",
                columns: new[] { "tenant_id", "rejected_at" });

            migrationBuilder.Sql(@"
CREATE TRIGGER rejected_hand_results_append_only BEFORE UPDATE OR DELETE ON finance.rejected_hand_results
FOR EACH ROW EXECUTE FUNCTION finance.reject_value_record_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reddedilmiş el sonucu kaydı (denetim kanıtı) varken geri dönülmez; silinmez.
            migrationBuilder.Sql(@"
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM finance.rejected_hand_results) THEN
        RAISE EXCEPTION 'Reddedilmiş el sonucu kaydı var; geri dönüş yapılamaz (kayıt silinmez).';
    END IF;
END $$;
DROP TRIGGER IF EXISTS rejected_hand_results_append_only ON finance.rejected_hand_results;");

            migrationBuilder.DropTable(
                name: "rejected_hand_results",
                schema: "finance");
        }
    }
}
