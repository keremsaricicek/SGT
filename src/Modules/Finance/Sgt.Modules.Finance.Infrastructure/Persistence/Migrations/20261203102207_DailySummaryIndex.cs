using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DailySummaryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_player_account_transactions_tenant_id_requested_at",
                schema: "finance",
                table: "player_account_transactions",
                columns: new[] { "tenant_id", "requested_at" },
                filter: "kind <> 'HandResult'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_player_account_transactions_tenant_id_requested_at",
                schema: "finance",
                table: "player_account_transactions");
        }
    }
}
