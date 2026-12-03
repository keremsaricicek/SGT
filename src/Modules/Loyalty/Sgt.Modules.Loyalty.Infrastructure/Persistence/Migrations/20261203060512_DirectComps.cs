using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DirectComps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "comp_policies",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    max_per_comp = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    approval_threshold = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    daily_user_limit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comp_policies", x => x.tenant_id);
                });

            migrationBuilder.CreateTable(
                name: "comp_policy_proposals",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    max_per_comp = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    approval_threshold = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    daily_user_limit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_comp_policy_proposals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "direct_comps",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    try_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    try_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_terminal = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    decision_reason_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    decision_correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_direct_comps", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_direct_comps_tenant_id_player_id_requested_at",
                schema: "loyalty",
                table: "direct_comps",
                columns: new[] { "tenant_id", "player_id", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_direct_comps_tenant_id_requested_by_requested_at",
                schema: "loyalty",
                table: "direct_comps",
                columns: new[] { "tenant_id", "requested_by", "requested_at" });

            migrationBuilder.CreateIndex(
                name: "ix_direct_comps_tenant_id_status_requested_at",
                schema: "loyalty",
                table: "direct_comps",
                columns: new[] { "tenant_id", "status", "requested_at" });

            // Doğrudan comp (Spec 022): CHECK kısıtları, dört göz DB'de de, tetikleyiciler.
            migrationBuilder.Sql(@"
ALTER TABLE loyalty.direct_comps
    ADD CONSTRAINT ck_direct_comps_amount CHECK (amount > 0 AND try_amount > 0 AND try_rate > 0),
    ADD CONSTRAINT ck_direct_comps_currency CHECK (currency IN ('TRY','EUR','GBP','USD')),
    ADD CONSTRAINT ck_direct_comps_kind CHECK (kind IN ('Food','Room','Transport','Cashback','Cash')),
    ADD CONSTRAINT ck_direct_comps_status CHECK (status IN ('Granted','Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_direct_comps_decision CHECK (
        (status IN ('Granted','Pending') AND decided_by IS NULL AND decided_at IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by));

ALTER TABLE loyalty.comp_policies
    ADD CONSTRAINT ck_comp_policies_values CHECK (approval_threshold > 0 AND approval_threshold <= max_per_comp AND max_per_comp <= daily_user_limit);

ALTER TABLE loyalty.comp_policy_proposals
    ADD CONSTRAINT ck_comp_policy_proposals_values CHECK (approval_threshold > 0 AND approval_threshold <= max_per_comp AND max_per_comp <= daily_user_limit),
    ADD CONSTRAINT ck_comp_policy_proposals_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_comp_policy_proposals_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by));

-- Comp kaydı silinmez; yalnız Pending'den karar ile çıkar. Karardan sonra hiçbir alan değişmez.
CREATE FUNCTION loyalty.guard_direct_comps() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'loyalty.direct_comps append-only: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'loyalty.direct_comps karardan sonra değiştirilemez';
    END IF;
    IF NEW.status NOT IN ('Approved','Rejected')
       OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.player_id <> OLD.player_id OR NEW.kind <> OLD.kind
       OR NEW.currency <> OLD.currency OR NEW.amount <> OLD.amount OR NEW.description <> OLD.description
       OR NEW.requested_at <> OLD.requested_at OR NEW.requested_by <> OLD.requested_by
       OR NEW.terminal <> OLD.terminal OR NEW.reason_code <> OLD.reason_code OR NEW.correlation_id <> OLD.correlation_id
       OR (NEW.status = 'Rejected' AND (NEW.try_rate <> OLD.try_rate OR NEW.try_amount <> OLD.try_amount)) THEN
        -- try_rate/try_amount yalnız ONAYDA değişebilir (kur onayda yeniden okunur); ret kararında sabittir.
        RAISE EXCEPTION 'loyalty.direct_comps yalnızca karar alanları değişebilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER direct_comps_guard BEFORE UPDATE OR DELETE ON loyalty.direct_comps
FOR EACH ROW EXECUTE FUNCTION loyalty.guard_direct_comps();

CREATE FUNCTION loyalty.guard_comp_policy_proposals() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'loyalty.comp_policy_proposals append-only: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'loyalty.comp_policy_proposals karardan sonra değiştirilemez';
    END IF;
    IF NEW.status NOT IN ('Approved','Rejected')
       OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.max_per_comp <> OLD.max_per_comp
       OR NEW.approval_threshold <> OLD.approval_threshold OR NEW.daily_user_limit <> OLD.daily_user_limit
       OR NEW.requested_at <> OLD.requested_at OR NEW.requested_by <> OLD.requested_by THEN
        RAISE EXCEPTION 'loyalty.comp_policy_proposals yalnızca karar alanları değişebilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER comp_policy_proposals_guard BEFORE UPDATE OR DELETE ON loyalty.comp_policy_proposals
FOR EACH ROW EXECUTE FUNCTION loyalty.guard_comp_policy_proposals();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS comp_policy_proposals_guard ON loyalty.comp_policy_proposals;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS loyalty.guard_comp_policy_proposals();");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS direct_comps_guard ON loyalty.direct_comps;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS loyalty.guard_direct_comps();");

            migrationBuilder.DropTable(
                name: "comp_policies",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "comp_policy_proposals",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "direct_comps",
                schema: "loyalty");
        }
    }
}
