using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;
using Sgt.Modules.Finance.Infrastructure.Persistence;
using Sgt.Modules.Loyalty.Infrastructure.Persistence;

namespace Sgt.Api.Tests;

/// <summary>Veri denetimi: Spec 020-026 migration'ları gerçek PostgreSQL'de Up → Down → Up çalışır; Down veriyi bilinçli taşır.</summary>
public sealed class MigrationRollbackTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task CasinoPlayer_migrations_roll_back_and_forward()
    {
        await RoundTrip<PlayerDbContext>("20261026102230_OutboxTenantScope");
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'casino_player' AND indexname = 'ix_players_tenant_id_birth_month_birth_day'"));
    }

    [Fact]
    public async Task Finance_cash_comp_migration_rolls_back_and_forward()
    {
        await RoundTrip<FinanceDbContext>("20261203040709_AddMarkersAndCrypto");
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'finance' AND table_name = 'cash_comp_payouts'"));
    }

    [Fact]
    public async Task Loyalty_down_copies_the_current_rate_back_into_the_single_rate_table()
    {
        var tenant = Guid.NewGuid();
        await Execute($@"INSERT INTO loyalty.rule_sets (tenant_id, version, try_per_point, min_redeem_points, max_redeem_points, silver_from, gold_from, platinum_from, expiry_months, effective_at)
            VALUES ('{tenant}', 1, 100, 1, 1000, 10, 20, 30, 0, now()), ('{tenant}', 2, 80.5, 1, 1000, 10, 20, 30, 0, now())");

        await using var scope = api.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<LoyaltyDbContext>().GetService<IMigrator>();
        await migrator.MigrateAsync("20261026102250_OutboxTenantScope");

        Assert.Equal(80.5m, await Scalar<decimal>($"SELECT try_per_point FROM loyalty.earning_rules WHERE tenant_id = '{tenant}'"));
        await migrator.MigrateAsync();
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'loyalty' AND table_name = 'points_entries' AND column_name = 'rule_version'"));
    }

    private async Task RoundTrip<TContext>(string downTo)
        where TContext : DbContext
    {
        await using var scope = api.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<TContext>().GetService<IMigrator>();
        await migrator.MigrateAsync(downTo);
        await migrator.MigrateAsync();
    }

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> Scalar(string sql) => await Scalar<long>(sql);

    private async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}
