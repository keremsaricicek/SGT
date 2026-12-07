using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StaffPayoutTitoKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_payouts_kind",
                schema: "finance",
                table: "staff_payouts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_payouts_kind",
                schema: "finance",
                table: "staff_payouts",
                sql: "kind IN ('Payroll','Advance','Handpay','Tito')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_staff_payouts_kind",
                schema: "finance",
                table: "staff_payouts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_staff_payouts_kind",
                schema: "finance",
                table: "staff_payouts",
                sql: "kind IN ('Payroll','Advance','Handpay')");
        }
    }
}
