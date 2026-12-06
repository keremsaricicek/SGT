using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TableActiveClosingStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "closing_stock",
                schema: "gaming_floor",
                table: "table_sessions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "gaming_floor",
                table: "gaming_tables",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "closing_stock",
                schema: "gaming_floor",
                table: "table_sessions");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "gaming_floor",
                table: "gaming_tables");
        }
    }
}
