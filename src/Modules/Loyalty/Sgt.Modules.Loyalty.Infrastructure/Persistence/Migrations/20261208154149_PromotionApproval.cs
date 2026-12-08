using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approval_decided_at",
                schema: "loyalty",
                table: "promotions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "approval_decided_by",
                schema: "loyalty",
                table: "promotions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "approval_status",
                schema: "loyalty",
                table: "promotions",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<Guid>(
                name: "defined_by",
                schema: "loyalty",
                table: "promotions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_promotions_approval",
                schema: "loyalty",
                table: "promotions",
                sql: "approval_status IN ('Pending','Approved','Rejected') AND (approval_decided_by IS NULL OR approval_decided_by <> defined_by)");

            migrationBuilder.Sql(@"
CREATE FUNCTION loyalty.guard_promotion_approval() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.defined_by IS DISTINCT FROM OLD.defined_by THEN RAISE EXCEPTION 'promotions defined_by değişmez.'; END IF;
    IF OLD.approval_status <> 'Pending' AND (NEW.approval_status IS DISTINCT FROM OLD.approval_status OR NEW.approval_decided_by IS DISTINCT FROM OLD.approval_decided_by OR NEW.approval_decided_at IS DISTINCT FROM OLD.approval_decided_at) THEN
        RAISE EXCEPTION 'promotions onay kararı değişmez.';
    END IF;
    IF OLD.approval_status = 'Rejected' AND NEW.is_active THEN RAISE EXCEPTION 'reddedilen kampanya açılamaz.'; END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER promotions_approval_guard BEFORE UPDATE ON loyalty.promotions FOR EACH ROW EXECUTE FUNCTION loyalty.guard_promotion_approval();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS promotions_approval_guard ON loyalty.promotions; DROP FUNCTION IF EXISTS loyalty.guard_promotion_approval();");
            migrationBuilder.DropCheckConstraint(
                name: "ck_promotions_approval",
                schema: "loyalty",
                table: "promotions");

            migrationBuilder.DropColumn(
                name: "approval_decided_at",
                schema: "loyalty",
                table: "promotions");

            migrationBuilder.DropColumn(
                name: "approval_decided_by",
                schema: "loyalty",
                table: "promotions");

            migrationBuilder.DropColumn(
                name: "approval_status",
                schema: "loyalty",
                table: "promotions");

            migrationBuilder.DropColumn(
                name: "defined_by",
                schema: "loyalty",
                table: "promotions");
        }
    }
}
