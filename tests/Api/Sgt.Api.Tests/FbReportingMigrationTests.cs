using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.FoodBeverage.Infrastructure.Persistence;
using Sgt.Modules.Reporting.Infrastructure.Persistence;

namespace Sgt.Api.Tests;

/// <summary>Veri denetimi: F&amp;B ve Reporting migration'ları (henüz birleşmemiş) gerçek PostgreSQL'de Up → Down → Up çalışır.</summary>
public sealed class FbReportingMigrationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Reporting_migration_rolls_back_to_empty_and_forward_with_guards()
    {
        await RoundTrip<ReportingDbContext>();

        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'target_proposals_guard'"));
        Assert.Equal(7L, await Scalar("SELECT count(*) FROM pg_constraint WHERE conname LIKE 'ck_target_proposals_%'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'reporting' AND indexname = 'ux_target_proposals_one_pending'"));
    }

    [Fact]
    public async Task FoodBeverage_migration_rolls_back_to_empty_and_forward_with_guards()
    {
        await RoundTrip<FbDbContext>();

        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'recipe_lines_append_only'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('tab_lines_closed_check', 'tab_payments_closed_check')"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'tab_lines_reversal_check'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_constraint WHERE conname LIKE 'fk_recipe_lines_%'"));
    }

    private async Task RoundTrip<TContext>()
        where TContext : DbContext
    {
        await using var scope = api.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<TContext>().GetService<IMigrator>();
        await migrator.MigrateAsync("0");
        await migrator.MigrateAsync();
    }

    private async Task<long> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
