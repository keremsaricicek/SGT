using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.Identity.Application.Ports;
using Sgt.Modules.Identity.Domain;
using Sgt.Modules.Hotel.Infrastructure.Persistence;

namespace Sgt.Api.Tests;

/// <summary>Veri denetimi: Otel migration'ları gerçek PostgreSQL'de Up → Down → Up çalışır; koruma nesneleri yeniden oluşur. Otel testleri aynı koleksiyonda sırayla koşar.</summary>
[Collection("Hotel")]
public sealed class HotelMigrationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Hotel_migrations_roll_back_to_empty_and_forward_with_guards()
    {
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var migrator = scope.ServiceProvider.GetRequiredService<HotelDbContext>().GetService<IMigrator>();
            await migrator.MigrateAsync("0");
            Assert.Equal(0L, await Scalar("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'hotel' AND table_name IN ('folios', 'folio_entries', 'service_bookings', 'unmatched_room_charges', 'reservations')"));
            Assert.Equal(0L, await Scalar("SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'hotel'"));
            await migrator.MigrateAsync();
        }

        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'folio_entries_immutable'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname IN ('folios_totals', 'folio_entries_totals')"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_constraint WHERE conname = 'ex_service_bookings_no_overlap'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_trigger WHERE tgname = 'unmatched_room_charges_guard'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'hotel' AND indexname = 'ux_folio_entries_source_once'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'hotel' AND indexname = 'ux_reservations_one_checked_in_per_room'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'hotel' AND indexname = 'ux_folio_reversals_one_pending' AND indexdef LIKE '%UNIQUE%' AND indexdef LIKE '%Pending%'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_constraint WHERE conname = 'fk_folio_reversals_folio_entries_tenant_id_entry_id'"));
        Assert.Equal(2L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'hotel' AND indexname IN ('ix_guests_last_name_prefix', 'ix_guests_first_name_prefix') AND indexdef LIKE '%text_pattern_ops%'"));
        Assert.Equal(1L, await Scalar("SELECT count(*) FROM pg_indexes WHERE schemaname = 'hr' AND indexname = 'ix_payroll_deferrals_tenant_id_employee_id'"));
    }

    [Fact]
    public void Hotel_screens_belong_to_the_SVista_license_and_cover_every_endpoint_permission()
    {
        var hotel = api.Services.GetRequiredService<IScreenCatalog>().All.Where(x => x.Code.StartsWith("hotel.", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(hotel);
        Assert.All(hotel, x => Assert.Equal(Product.SVista, x.Product));
        foreach (var code in new[] { "hotel.folios:assign_unmatched", "hotel.casino:link", "hotel.services:complete", "hotel.housekeeping:inspect", "hotel.settings:approve", "hotel.payments:take" })
        {
            var parts = code.Split(':');
            Assert.Contains(hotel, x => x.Code == parts[0] && x.Actions.Contains(parts[1]));
        }
    }

    private async Task<long> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
