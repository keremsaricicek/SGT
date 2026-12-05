using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.GamingFloor.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RatingFinishedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_ratings_tenant_finished_at",
                schema: "gaming_floor",
                table: "ratings",
                columns: new[] { "tenant_id", "finished_at" },
                filter: "finished_at IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ratings_tenant_finished_at",
                schema: "gaming_floor",
                table: "ratings");
        }
    }
}
