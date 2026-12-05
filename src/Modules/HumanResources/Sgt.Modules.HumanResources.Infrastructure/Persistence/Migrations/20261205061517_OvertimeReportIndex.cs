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
            migrationBuilder.CreateIndex(
                name: "ix_overtime_tenant_work_date",
                schema: "hr",
                table: "overtime_requests",
                columns: new[] { "tenant_id", "work_date" },
                filter: "status = 'Approved'");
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
