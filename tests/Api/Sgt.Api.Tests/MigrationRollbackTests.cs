using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;
using Sgt.Modules.Finance.Infrastructure.Persistence;
using Sgt.Modules.GamingFloor.Infrastructure.Persistence;
using Sgt.Modules.HumanResources.Infrastructure.Persistence;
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
    public async Task Finance_all_unmerged_migrations_roll_back_to_the_merged_baseline_and_forward_with_the_new_objects()
    {
        await RoundTrip<FinanceDbContext>("20261026102237_OutboxTenantScope");

        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'finance' AND indexname = 'ix_player_account_transactions_tenant_id_decided_at'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'finance' AND indexname = 'ix_vault_ledger_entries_tenant_id_instrument_currency' AND indexdef LIKE '%INCLUDE (amount)%'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'finance' AND table_name = 'rejected_hand_results' AND column_name IN ('status', 'kind')"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_constraint WHERE conname = 'ck_cash_comp_payouts_amount' AND pg_get_constraintdef(oid) LIKE '%round%'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_constraint WHERE conname IN ('ck_facility_setting_versions_bounds', 'ck_facility_setting_proposals_bounds')"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('staff_payouts_guard', 'staff_payouts_has_transaction')"));
        Assert.Equal(3L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('hotel_cash_movements_guard', 'hotel_cash_movements_has_transaction', 'cage_transactions_hotel_cash_record')"));
    }

    [Fact]
    public async Task HumanResources_payroll_deferral_and_cancellation_migration_rolls_back_and_forward()
    {
        await RoundTrip<HrDbContext>("20261205061517_OvertimeReportIndex");

        Assert.Equal(2L, await Scalar("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'hr' AND table_name IN ('payroll_deferrals', 'payroll_item_cancellations')"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'payroll_item_cancellations_guard'"));
    }

    [Fact]
    public async Task GamingFloor_inspector_migrations_roll_back_and_forward_with_currency_and_indexes()
    {
        await RoundTrip<FloorDbContext>("20261026102244_OutboxTenantScope");

        Assert.Equal(1L, await Scalar("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'gaming_floor' AND table_name = 'chip_entries' AND column_name = 'currency'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'gaming_floor' AND indexname IN ('ix_chip_entries_tenant_id_at', 'ix_ratings_tenant_id_table_id_started_at')"));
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
