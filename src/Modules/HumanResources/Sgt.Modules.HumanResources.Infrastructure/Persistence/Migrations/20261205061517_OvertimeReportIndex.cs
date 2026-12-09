using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OvertimeReportIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // CONCURRENTLY: büyüyen tabloda yazmayı kilitlemez; işlem dışı çalışmak zorunda (suppressTransaction). IF NOT EXISTS: yarım kalan çalıştırma tekrarlanabilir.
            migrationBuilder.Sql("CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_overtime_tenant_work_date ON hr.overtime_requests (tenant_id, work_date) WHERE status = 'Approved';", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_overtime_tenant_work_date",
                schema: "hr",
                table: "overtime_requests");
        }
    }
}
