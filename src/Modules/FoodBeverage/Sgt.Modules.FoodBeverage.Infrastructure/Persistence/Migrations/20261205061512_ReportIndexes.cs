using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.FoodBeverage.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_tabs_tenant_closed_at",
                schema: "fb",
                table: "tabs",
                columns: new[] { "tenant_id", "closed_at" },
                filter: "status = 'Closed'");

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_tenant_at",
                schema: "fb",
                table: "stock_movements",
                columns: new[] { "tenant_id", "at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_tabs_tenant_closed_at",
                schema: "fb",
                table: "tabs");

            migrationBuilder.DropIndex(
                name: "ix_stock_movements_tenant_at",
                schema: "fb",
                table: "stock_movements");
        }
    }
}
