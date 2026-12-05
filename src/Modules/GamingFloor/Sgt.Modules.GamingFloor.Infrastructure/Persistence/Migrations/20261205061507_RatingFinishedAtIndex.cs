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
            // CONCURRENTLY: büyüyen tabloda yazmayı kilitlemez; işlem dışı çalışmak zorunda (suppressTransaction). IF NOT EXISTS: yarım kalan çalıştırma tekrarlanabilir.
            migrationBuilder.Sql("CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_ratings_tenant_finished_at ON gaming_floor.ratings (tenant_id, finished_at) WHERE finished_at IS NOT NULL;", suppressTransaction: true);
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
