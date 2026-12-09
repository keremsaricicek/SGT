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
            // CONCURRENTLY: büyüyen tabloda yazmayı kilitlemez; işlem dışı çalışmak zorunda (suppressTransaction). IF NOT EXISTS: yarım kalan çalıştırma tekrarlanabilir.
            migrationBuilder.Sql("CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_tabs_tenant_closed_at ON fb.tabs (tenant_id, closed_at) WHERE status = 'Closed';", suppressTransaction: true);
            migrationBuilder.Sql("CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_stock_movements_tenant_at ON fb.stock_movements (tenant_id, at);", suppressTransaction: true);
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
