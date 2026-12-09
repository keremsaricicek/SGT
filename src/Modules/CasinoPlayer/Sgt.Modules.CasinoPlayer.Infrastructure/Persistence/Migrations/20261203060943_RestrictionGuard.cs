using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictionGuard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Kısıt satırı silinmez; yalnızca kaldırma alanları bir kez doldurulabilir (Spec 024 KK6).
            migrationBuilder.Sql(@"
CREATE FUNCTION casino_player.guard_player_restrictions() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'player_restrictions silinemez.' USING ERRCODE = 'restrict_violation';
    END IF;
    IF OLD.removed_at IS NOT NULL
       OR (to_jsonb(NEW) - 'removed_by' - 'removed_at') IS DISTINCT FROM (to_jsonb(OLD) - 'removed_by' - 'removed_at') THEN
        RAISE EXCEPTION 'player_restrictions yalnızca kaldırılabilir; başka değişiklik yapılamaz.' USING ERRCODE = 'restrict_violation';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;
CREATE TRIGGER player_restrictions_guard BEFORE UPDATE OR DELETE ON casino_player.player_restrictions
FOR EACH ROW EXECUTE FUNCTION casino_player.guard_player_restrictions();");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS player_restrictions_guard ON casino_player.player_restrictions; DROP FUNCTION IF EXISTS casino_player.guard_player_restrictions();");

        }
    }
}
