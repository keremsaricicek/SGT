using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.Accounting.Infrastructure.Persistence;

namespace Sgt.Api.Tests;

/// <summary>Veri denetimi: Accounting migration'ı gerçek PostgreSQL'de Up → Down (boşa) → Up çalışır; tetikleyici ve kısıtlar geri gelir.</summary>
public sealed class AccountingMigrationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Accounting_migration_rolls_back_to_empty_and_forward_with_guards()
    {
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var migrator = scope.ServiceProvider.GetRequiredService<AccountingDbContext>().GetService<IMigrator>();
            await migrator.MigrateAsync("0");
            Assert.Equal(0L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname LIKE 'journal%' AND NOT tgisinternal"));
            await migrator.MigrateAsync();
        }

        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('journals_append_only', 'journal_lines_append_only')"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'journal_lines_balanced' AND tgdeferrable"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'journals_complete' AND tgdeferrable"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'journals_period_open'"));
        Assert.Equal(3L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('reversal_requests_guard', 'mapping_proposals_guard', 'suspense_items_guard')"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('period_reopenings_guard', 'period_reopenings_no_delete')"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'accounting' AND indexname = 'ux_journals_one_reversal'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'accounting' AND indexname = 'ux_journals_source_once'"));
    }

    private async Task<long> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}

/// <summary>Veri denetimi V4: ledger/dönem verisi varken Down reddedilir (Finance fb_cash kalıbı); kayıtlar ve tetikleyiciler yerinde kalır.</summary>
public sealed class AccountingMigrationDataGuardTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Down_is_refused_while_period_or_journal_data_exists()
    {
        await using (var connection = new NpgsqlConnection(api.ConnectionString))
        {
            await connection.OpenAsync();
            await using var insert = new NpgsqlCommand(
                $"INSERT INTO accounting.period_locks (tenant_id, id, year, month, locked_at, actor_id, terminal, reason_code, correlation_id) VALUES ('{ApiFactory.Tenant.Value}', gen_random_uuid(), 2033, 1, now(), gen_random_uuid(), 'T', 'ACC', gen_random_uuid())",
                connection);
            await insert.ExecuteNonQueryAsync();
        }

        await using var scope = api.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AccountingDbContext>().GetService<IMigrator>();
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("0"));
        Assert.Contains("geri dönüş yapılamaz", refused.ToString(), StringComparison.Ordinal);

        await using var check = new NpgsqlConnection(api.ConnectionString);
        await check.OpenAsync();
        await using var count = new NpgsqlCommand("SELECT (SELECT count(*) FROM accounting.period_locks) + (SELECT count(*) FROM pg_trigger WHERE tgname = 'journals_append_only')", check);
        Assert.Equal(2L, (long)(await count.ExecuteScalarAsync())!);
    }
}
