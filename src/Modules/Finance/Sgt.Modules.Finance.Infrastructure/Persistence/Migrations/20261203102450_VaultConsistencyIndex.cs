using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sgt.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VaultConsistencyIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_vault_ledger_entries_tenant_id_instrument_currency",
                schema: "finance",
                table: "vault_ledger_entries",
                columns: new[] { "tenant_id", "instrument", "currency" },
                filter: "account = 'Vault'")
                .Annotation("Npgsql:IndexInclude", new[] { "amount" }); // yalnız dizin taraması (heap'e inmeden toplam)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_vault_ledger_entries_tenant_id_instrument_currency",
                schema: "finance",
                table: "vault_ledger_entries");
        }
    }
}
