using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Loyalty.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionsTournaments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "coupons",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    promotion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    try_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    try_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    needs_approval = table.Column<bool>(type: "boolean", nullable: false),
                    issued_by = table.Column<Guid>(type: "uuid", nullable: false),
                    issued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approval_decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approval_decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    redeem_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    redeemed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    void_reason = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_coupons", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_coupons_amount", "amount > 0 AND try_amount > 0 AND try_rate > 0");
                    table.CheckConstraint("ck_coupons_approval", "status <> 'PendingApproval' OR (needs_approval AND approval_decided_by IS NULL)");
                    table.CheckConstraint("ck_coupons_code", "code ~ '^[A-Z0-9]{12}$'");
                    table.CheckConstraint("ck_coupons_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_coupons_four_eyes", "approval_decided_by IS NULL OR approval_decided_by <> issued_by");
                    table.CheckConstraint("ck_coupons_redeemed", "(status = 'Redeemed') = (redeem_request_id IS NOT NULL AND redeemed_at IS NOT NULL AND redeemed_by IS NOT NULL)");
                    table.CheckConstraint("ck_coupons_status", "status IN ('PendingApproval','Issued','Redeemed','Voided')");
                });

            migrationBuilder.CreateTable(
                name: "promotions",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    total_limit = table.Column<int>(type: "integer", nullable: false),
                    per_player_limit = table.Column<int>(type: "integer", nullable: false),
                    issued_count = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_promotions", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_promotions_code", "code ~ '^[A-Z0-9-]{2,30}$'");
                    table.CheckConstraint("ck_promotions_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_promotions_values", "amount > 0 AND total_limit BETWEEN 1 AND 1000000 AND per_player_limit BETWEEN 1 AND total_limit AND issued_count BETWEEN 0 AND total_limit");
                });

            migrationBuilder.CreateTable(
                name: "tournament_entries",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registration_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tournament_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    withdrawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    score = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tournament_entries", x => new { x.tenant_id, x.registration_id });
                    table.CheckConstraint("ck_tournament_entries_score", "score IS NULL OR score >= 0");
                });

            migrationBuilder.CreateTable(
                name: "tournament_prizes",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tournament_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place = table.Column<int>(type: "integer", nullable: false),
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tournament_prizes", x => new { x.tenant_id, x.tournament_id, x.place });
                    table.CheckConstraint("ck_tournament_prizes_amount", "amount > 0 AND place >= 1");
                });

            migrationBuilder.CreateTable(
                name: "tournaments",
                schema: "loyalty",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    currency = table.Column<string>(type: "character(3)", nullable: false),
                    entry_fee = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    max_players = table.Column<int>(type: "integer", nullable: false),
                    prize_percents = table.Column<decimal[]>(type: "numeric(5,2)[]", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    finish_requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                    finish_decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    finish_decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tournaments", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tournaments_currency", "currency IN ('TRY','EUR','GBP','USD')");
                    table.CheckConstraint("ck_tournaments_four_eyes", "finish_decided_by IS NULL OR finish_decided_by <> finish_requested_by");
                    table.CheckConstraint("ck_tournaments_status", "status IN ('Registration','Running','FinishPending','Finished')");
                    table.CheckConstraint("ck_tournaments_values", "entry_fee >= 0 AND max_players BETWEEN 2 AND 1000 AND cardinality(prize_percents) BETWEEN 1 AND 10");
                });

            migrationBuilder.CreateIndex(
                name: "ix_coupons_tenant_id_code",
                schema: "loyalty",
                table: "coupons",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_coupons_tenant_id_player_id_issued_at",
                schema: "loyalty",
                table: "coupons",
                columns: new[] { "tenant_id", "player_id", "issued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_coupons_tenant_id_promotion_id_player_id",
                schema: "loyalty",
                table: "coupons",
                columns: new[] { "tenant_id", "promotion_id", "player_id" });

            migrationBuilder.CreateIndex(
                name: "ix_coupons_tenant_id_redeem_request_id",
                schema: "loyalty",
                table: "coupons",
                columns: new[] { "tenant_id", "redeem_request_id" },
                unique: true,
                filter: "redeem_request_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_coupons_tenant_id_status_issued_at",
                schema: "loyalty",
                table: "coupons",
                columns: new[] { "tenant_id", "status", "issued_at" });

            migrationBuilder.CreateIndex(
                name: "ix_promotions_tenant_id_code",
                schema: "loyalty",
                table: "promotions",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tournament_entries_tenant_id_tournament_id",
                schema: "loyalty",
                table: "tournament_entries",
                columns: new[] { "tenant_id", "tournament_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tournament_entries_tenant_id_tournament_id_player_id",
                schema: "loyalty",
                table: "tournament_entries",
                columns: new[] { "tenant_id", "tournament_id", "player_id" },
                unique: true,
                filter: "withdrawn_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tournaments_tenant_id_status_created_at",
                schema: "loyalty",
                table: "tournaments",
                columns: new[] { "tenant_id", "status", "created_at" });

            migrationBuilder.Sql(@"
CREATE FUNCTION loyalty.reject_promo_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION '% kaydı değiştirilemez veya silinemez (append-only).', TG_TABLE_NAME;
END $$;
CREATE TRIGGER tournament_prizes_guard BEFORE UPDATE OR DELETE ON loyalty.tournament_prizes FOR EACH ROW EXECUTE FUNCTION loyalty.reject_promo_mutation();
CREATE TRIGGER tournament_prizes_no_truncate BEFORE TRUNCATE ON loyalty.tournament_prizes FOR EACH STATEMENT EXECUTE FUNCTION loyalty.reject_promo_mutation();

CREATE FUNCTION loyalty.guard_promo_tables() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION '% kaydı silinemez.', TG_TABLE_NAME; END IF;
    IF TG_TABLE_NAME = 'promotions' THEN
        IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.code IS DISTINCT FROM OLD.code OR NEW.currency IS DISTINCT FROM OLD.currency
           OR NEW.amount IS DISTINCT FROM OLD.amount OR NEW.valid_until IS DISTINCT FROM OLD.valid_until OR NEW.total_limit IS DISTINCT FROM OLD.total_limit
           OR NEW.per_player_limit IS DISTINCT FROM OLD.per_player_limit THEN
            RAISE EXCEPTION 'promotions tanım alanları değişmez.';
        END IF;
    ELSIF TG_TABLE_NAME = 'coupons' THEN
        IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.promotion_id IS DISTINCT FROM OLD.promotion_id OR NEW.player_id IS DISTINCT FROM OLD.player_id
           OR NEW.code IS DISTINCT FROM OLD.code OR NEW.currency IS DISTINCT FROM OLD.currency OR NEW.amount IS DISTINCT FROM OLD.amount OR NEW.try_rate IS DISTINCT FROM OLD.try_rate
           OR NEW.try_amount IS DISTINCT FROM OLD.try_amount OR NEW.expires_at IS DISTINCT FROM OLD.expires_at OR NEW.issued_by IS DISTINCT FROM OLD.issued_by
           OR NEW.issued_at IS DISTINCT FROM OLD.issued_at OR NEW.needs_approval IS DISTINCT FROM OLD.needs_approval THEN
            RAISE EXCEPTION 'coupons asıl alanları değişmez.';
        END IF;
        IF NEW.status IS DISTINCT FROM OLD.status AND NOT (
            (OLD.status = 'PendingApproval' AND NEW.status IN ('Issued','Voided'))
            OR (OLD.status = 'Issued' AND NEW.status IN ('Redeemed','Voided'))) THEN
            RAISE EXCEPTION 'coupons durum geçişi geçersiz: % -> %', OLD.status, NEW.status;
        END IF;
        IF OLD.approval_decided_by IS NOT NULL AND (NEW.approval_decided_by IS DISTINCT FROM OLD.approval_decided_by OR NEW.approval_decided_at IS DISTINCT FROM OLD.approval_decided_at) THEN
            RAISE EXCEPTION 'coupons onay kararı değişmez.';
        END IF;
        IF OLD.redeem_request_id IS NOT NULL THEN RAISE EXCEPTION 'kullanılmış kupon değişmez.'; END IF;
    ELSIF TG_TABLE_NAME = 'tournaments' THEN
        IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.id IS DISTINCT FROM OLD.id OR NEW.currency IS DISTINCT FROM OLD.currency OR NEW.entry_fee IS DISTINCT FROM OLD.entry_fee
           OR NEW.max_players IS DISTINCT FROM OLD.max_players OR NEW.prize_percents IS DISTINCT FROM OLD.prize_percents THEN
            RAISE EXCEPTION 'tournaments tanım alanları değişmez.';
        END IF;
        IF NEW.status IS DISTINCT FROM OLD.status AND NOT (
            (OLD.status = 'Registration' AND NEW.status = 'Running')
            OR (OLD.status = 'Running' AND NEW.status = 'FinishPending')
            OR (OLD.status = 'FinishPending' AND NEW.status IN ('Finished','Running'))) THEN
            RAISE EXCEPTION 'tournaments durum geçişi geçersiz: % -> %', OLD.status, NEW.status;
        END IF;
        IF OLD.status = 'Finished' THEN RAISE EXCEPTION 'biten turnuva değişmez.'; END IF;
    ELSIF TG_TABLE_NAME = 'tournament_entries' THEN
        IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.registration_id IS DISTINCT FROM OLD.registration_id OR NEW.tournament_id IS DISTINCT FROM OLD.tournament_id
           OR NEW.player_id IS DISTINCT FROM OLD.player_id OR NEW.registered_at IS DISTINCT FROM OLD.registered_at THEN
            RAISE EXCEPTION 'tournament_entries asıl alanları değişmez.';
        END IF;
        IF OLD.withdrawn_at IS NOT NULL THEN RAISE EXCEPTION 'geri çekilmiş kayıt değişmez.'; END IF;
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER promotions_guard BEFORE UPDATE OR DELETE ON loyalty.promotions FOR EACH ROW EXECUTE FUNCTION loyalty.guard_promo_tables();
CREATE TRIGGER coupons_guard BEFORE UPDATE OR DELETE ON loyalty.coupons FOR EACH ROW EXECUTE FUNCTION loyalty.guard_promo_tables();
CREATE TRIGGER tournaments_guard BEFORE UPDATE OR DELETE ON loyalty.tournaments FOR EACH ROW EXECUTE FUNCTION loyalty.guard_promo_tables();
CREATE TRIGGER tournament_entries_guard BEFORE UPDATE OR DELETE ON loyalty.tournament_entries FOR EACH ROW EXECUTE FUNCTION loyalty.guard_promo_tables();
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS loyalty.guard_promo_tables() CASCADE; DROP FUNCTION IF EXISTS loyalty.reject_promo_mutation() CASCADE;");
            migrationBuilder.DropTable(
                name: "coupons",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "promotions",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "tournament_entries",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "tournament_prizes",
                schema: "loyalty");

            migrationBuilder.DropTable(
                name: "tournaments",
                schema: "loyalty");
        }
    }
}
