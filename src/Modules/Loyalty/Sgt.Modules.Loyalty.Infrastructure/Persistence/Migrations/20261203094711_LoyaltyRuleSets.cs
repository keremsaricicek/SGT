using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyRuleSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_points_entries_tenant_id_player_id_source_id",
                schema: "loyalty",
                table: "points_entries");

            migrationBuilder.CreateTable(
                name: "rule_proposals",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_version = table.Column<int>(type: "integer", nullable: false),
                    try_per_point = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    min_redeem_points = table.Column<long>(type: "bigint", nullable: false),
                    max_redeem_points = table.Column<long>(type: "bigint", nullable: false),
                    silver_from = table.Column<long>(type: "bigint", nullable: false),
                    gold_from = table.Column<long>(type: "bigint", nullable: false),
                    platinum_from = table.Column<long>(type: "bigint", nullable: false),
                    expiry_months = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("pk_rule_proposals", x => new { x.tenant_id, x.id });
                });

            migrationBuilder.CreateTable(
                name: "rule_sets",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    try_per_point = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    min_redeem_points = table.Column<long>(type: "bigint", nullable: false),
                    max_redeem_points = table.Column<long>(type: "bigint", nullable: false),
                    silver_from = table.Column<long>(type: "bigint", nullable: false),
                    gold_from = table.Column<long>(type: "bigint", nullable: false),
                    platinum_from = table.Column<long>(type: "bigint", nullable: false),
                    expiry_months = table.Column<int>(type: "integer", nullable: false),
                    effective_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rule_sets", x => new { x.tenant_id, x.version });
                });

            // Eski tek-oran kaydı ilk sürüm olarak taşınır (diğer alanlar varsayılan); sonra tablo kalkar.
            migrationBuilder.Sql(@"
INSERT INTO loyalty.rule_sets (tenant_id, version, try_per_point, min_redeem_points, max_redeem_points, silver_from, gold_from, platinum_from, expiry_months, effective_at, proposal_id, approved_by)
SELECT tenant_id, 1, try_per_point, 1, 100000, 1000, 5000, 20000, 0, now(), NULL, NULL FROM loyalty.earning_rules;");
            migrationBuilder.DropTable(
                name: "earning_rules",
                schema: "loyalty");

            // Kazanım kaydına kural sürümü (düzeltme aynı sürümle hesaplanır). Eski kayıtlar taşınan ilk sürüme bağlanır;
            // kural seti olmayan tenant'ta null kalır (güncel kural geçerli).
            migrationBuilder.AddColumn<int>(
                name: "rule_version",
                schema: "loyalty",
                table: "points_entries",
                type: "integer",
                nullable: true);
            migrationBuilder.Sql(@"
UPDATE loyalty.points_entries p SET rule_version = 1
WHERE p.kind = 'Earned' AND EXISTS (SELECT 1 FROM loyalty.rule_sets r WHERE r.tenant_id = p.tenant_id AND r.version = 1);");

            // Spec 025: CHECK kısıtları, dört göz DB'de de, değişmez sürümler ve öneri tetikleyicileri.
            migrationBuilder.Sql(@"
ALTER TABLE loyalty.rule_sets
    ADD CONSTRAINT ck_rule_sets_values CHECK (
        version >= 1 AND try_per_point > 0 AND min_redeem_points >= 1 AND min_redeem_points <= max_redeem_points
        AND silver_from > 0 AND silver_from < gold_from AND gold_from < platinum_from AND expiry_months BETWEEN 0 AND 120);

ALTER TABLE loyalty.rule_proposals
    ADD CONSTRAINT ck_rule_proposals_values CHECK (
        try_per_point > 0 AND min_redeem_points >= 1 AND min_redeem_points <= max_redeem_points
        AND silver_from > 0 AND silver_from < gold_from AND gold_from < platinum_from AND expiry_months BETWEEN 0 AND 120),
    ADD CONSTRAINT ck_rule_proposals_status CHECK (status IN ('Pending','Approved','Rejected')),
    ADD CONSTRAINT ck_rule_proposals_decision CHECK (
        (status = 'Pending' AND decided_by IS NULL AND decided_at IS NULL)
        OR (status IN ('Approved','Rejected') AND decided_by IS NOT NULL AND decided_at IS NOT NULL AND decided_by <> requested_by));

-- Kural sürümleri değişmez ve silinmez.
CREATE FUNCTION loyalty.reject_rule_set_mutation() RETURNS trigger AS $$
BEGIN
    RAISE EXCEPTION 'loyalty.rule_sets append-only: % yasak', TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER rule_sets_append_only BEFORE UPDATE OR DELETE ON loyalty.rule_sets
FOR EACH ROW EXECUTE FUNCTION loyalty.reject_rule_set_mutation();

-- Öneri silinmez; yalnız Pending'den karar ile çıkar.
CREATE FUNCTION loyalty.guard_rule_proposals() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'loyalty.rule_proposals append-only: DELETE yasak';
    END IF;
    IF OLD.status <> 'Pending' THEN
        RAISE EXCEPTION 'loyalty.rule_proposals karardan sonra değiştirilemez';
    END IF;
    IF NEW.status NOT IN ('Approved','Rejected')
       OR NEW.tenant_id <> OLD.tenant_id OR NEW.id <> OLD.id OR NEW.base_version <> OLD.base_version
       OR NEW.try_per_point <> OLD.try_per_point OR NEW.min_redeem_points <> OLD.min_redeem_points OR NEW.max_redeem_points <> OLD.max_redeem_points
       OR NEW.silver_from <> OLD.silver_from OR NEW.gold_from <> OLD.gold_from OR NEW.platinum_from <> OLD.platinum_from
       OR NEW.expiry_months <> OLD.expiry_months OR NEW.requested_at <> OLD.requested_at OR NEW.requested_by <> OLD.requested_by THEN
        RAISE EXCEPTION 'loyalty.rule_proposals yalnızca karar alanları değişebilir';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER rule_proposals_guard BEFORE UPDATE OR DELETE ON loyalty.rule_proposals
FOR EACH ROW EXECUTE FUNCTION loyalty.guard_rule_proposals();");

            migrationBuilder.CreateIndex(
                name: "ix_points_entries_tenant_id_kind_at",
                schema: "loyalty",
                table: "points_entries",
                columns: new[] { "tenant_id", "kind", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_points_entries_tenant_id_player_id_at",
                schema: "loyalty",
                table: "points_entries",
                columns: new[] { "tenant_id", "player_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ux_points_entries_expiry_run",
                schema: "loyalty",
                table: "points_entries",
                columns: new[] { "tenant_id", "player_id", "source_id" },
                unique: true,
                filter: "kind = 'Expired'");

            migrationBuilder.CreateIndex(
                name: "ix_rule_sets_tenant_id_proposal_id",
                schema: "loyalty",
                table: "rule_sets",
                columns: new[] { "tenant_id", "proposal_id" },
                unique: true,
                filter: "proposal_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Geri dönüş: tek oranlı eski tabloya GÜNCEL (en yüksek sürüm) oran kopyalanır; önceki sürümler, kademe eşikleri,
            // harcama sınırları, süre bilgisi ve öneriler eski şemada karşılığı olmadığı için kaybolur (kasıtlı, geri dönüşsüz kısım).
            migrationBuilder.CreateTable(
                name: "earning_rules",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    try_per_point = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_earning_rules", x => x.tenant_id);
                });
            migrationBuilder.Sql(@"
INSERT INTO loyalty.earning_rules (tenant_id, try_per_point)
SELECT DISTINCT ON (tenant_id) tenant_id, try_per_point FROM loyalty.rule_sets ORDER BY tenant_id, version DESC;");

            migrationBuilder.DropColumn(
                name: "rule_version",
                schema: "loyalty",
                table: "points_entries");

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS rule_proposals_guard ON loyalty.rule_proposals;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS loyalty.guard_rule_proposals();");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS rule_sets_append_only ON loyalty.rule_sets;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS loyalty.reject_rule_set_mutation();");
            migrationBuilder.DropTable(
                name: "rule_proposals",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "rule_sets",
                schema: "loyalty");

            migrationBuilder.DropIndex(
                name: "ix_points_entries_tenant_id_kind_at",
                schema: "loyalty",
                table: "points_entries");

            migrationBuilder.DropIndex(
                name: "ix_points_entries_tenant_id_player_id_at",
                schema: "loyalty",
                table: "points_entries");

            migrationBuilder.DropIndex(
                name: "ux_points_entries_expiry_run",
                schema: "loyalty",
                table: "points_entries");

            migrationBuilder.CreateIndex(
                name: "ix_points_entries_tenant_id_player_id_source_id",
                schema: "loyalty",
                table: "points_entries",
                columns: new[] { "tenant_id", "player_id", "source_id" });
        }
    }
}
