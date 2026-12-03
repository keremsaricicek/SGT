using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.Audit.Application.Search;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.GamingFloor.Application.Hands;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.GamingFloor.Infrastructure.Persistence;

namespace Sgt.Api.Tests;

/// <summary>Spec 027-029: inspector el sonu, kayıtlı cihaz kuralı, canlı chip takibi, DB bütünlüğü.</summary>
public sealed class InspectorApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Inspector_flow_registered_device_hand_end_live_view_finish_and_audit()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create", "live.tables:define", "live.table_session:open", "live.rating:start", "live.rating:finish",
            "live.hands:record", "live.chip_tracking:view", "live.devices:register", "live.devices:revoke");
        var correlation = Guid.NewGuid();
        admin.DefaultRequestHeaders.Add("X-Correlation-Id", correlation.ToString());
        var terminal = $"TAB-{Guid.NewGuid():N}"[..12].ToUpperInvariant();

        var invalid = await admin.PostAsJsonAsync("/api/v1/floor/terminals", new { code = "IP:10.0.0.1", kind = "Tablet", reasonCode = "SETUP" });
        var register = await admin.PostAsJsonAsync("/api/v1/floor/terminals", new { code = terminal, kind = "Tablet", reasonCode = "SETUP" });
        var player = (await (await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "El", lastName = "Sonu", birthDate = "1981-03-03", nationality = "GB", documentType = "Passport",
            documentNumber = $"H{Guid.NewGuid():N}"[..10], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!;
        var table = await admin.PostAsJsonAsync("/api/v1/floor/tables", new
        {
            code = $"bj-{Guid.NewGuid():N}"[..10], gameType = "Blackjack", currency = "TRY", minBet = 100m, maxBet = 10_000m, houseEdgePercent = 2m, handsPerHour = 60,
            reasonCode = "SETUP",
        });
        var tableId = (await table.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await admin.PostAsJsonAsync($"/api/v1/floor/tables/{tableId}/open", new { reasonCode = "OPEN", openingStock = 100_000m });
        var rating = await admin.PostAsJsonAsync("/api/v1/floor/ratings", new { tableId, playerId = player.PlayerId, seat = 4, openingChips = 5_000m, reasonCode = "RATE" });
        var ratingId = (await rating.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var requestId = Guid.NewGuid();

        var fromPersonal = await Hand(admin, ratingId, requestId, "MY-PHONE", 500m, 750m);
        var ok = await Hand(admin, ratingId, requestId, terminal, 500m, 750m);
        var again = await Hand(admin, ratingId, requestId, terminal, 500m, 750m);
        var mismatch = await Hand(admin, ratingId, requestId, terminal, 500m, 800m);
        var second = await Hand(admin, ratingId, Guid.NewGuid(), terminal, 300m, -250m);
        var tooMuch = await Hand(admin, ratingId, Guid.NewGuid(), terminal, 300m, -90_000m);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, fromPersonal.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(await ok.Content.ReadAsStringAsync(), await again.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);

        var view = (await admin.GetFromJsonAsync<TableChipsView>($"/api/v1/floor/tables/{tableId}/chips"))!;
        Assert.Equal(100_000m, view.OpeningStock);
        Assert.Equal(-500m, view.HouseResult);
        var seat = Assert.Single(view.Players);
        Assert.Equal(4, seat.Seat);
        Assert.Equal(5_500m, seat.ChipsInFront);
        Assert.Equal(800m, seat.TotalWagered);
        Assert.Equal(2, seat.HandCount);

        var finish = await admin.PostAsJsonAsync($"/api/v1/floor/ratings/{ratingId}/finish-from-hands", new { reasonCode = "RATE" });
        var afterFinish = await Hand(admin, ratingId, Guid.NewGuid(), terminal, 300m, 10m);
        Assert.Equal(HttpStatusCode.NoContent, finish.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, afterFinish.StatusCode);

        var deadline = DateTime.UtcNow.AddSeconds(15);
        List<AuditEntryView>? entries;
        do
        {
            await Task.Delay(200);
            entries = await admin.GetFromJsonAsync<List<AuditEntryView>>($"/api/v1/audit/entries?correlationId={correlation}");
        }
        while (entries!.Count(e => e.EventType == typeof(PlayerChipsChangedV1).FullName) < 2 && DateTime.UtcNow < deadline);

        Assert.Equal(2, entries!.Count(e => e.EventType == typeof(PlayerChipsChangedV1).FullName));
        Assert.Contains(entries!, e => e.EventType == typeof(PlayerRatedV1).FullName);

        var terminalId = (await register.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await admin.PostAsJsonAsync($"/api/v1/floor/terminals/{terminalId}/revoke", new { reasonCode = "LOST" });
        Assert.Equal(HttpStatusCode.Forbidden, (await Hand(admin, ratingId, Guid.NewGuid(), terminal, 300m, 10m)).StatusCode);
    }

    [Fact]
    public async Task Chip_entries_are_append_only_tenant_checked_and_block_rollback()
    {
        var (tenant, ratingId, requestId) = await SeedEntry();

        await Assert.ThrowsAsync<PostgresException>(() => Execute($"UPDATE gaming_floor.chip_entries SET chip_delta = 1 WHERE request_id = '{requestId}'"));
        await Assert.ThrowsAsync<PostgresException>(() => Execute($"DELETE FROM gaming_floor.chip_entries WHERE request_id = '{requestId}'"));
        await Assert.ThrowsAsync<PostgresException>(() => Execute(Insert(Guid.NewGuid(), ratingId, Guid.NewGuid(), "Hand", 100m, 50m, 100m)));
        await Assert.ThrowsAsync<PostgresException>(() => Execute(Insert(tenant, ratingId, Guid.NewGuid(), "Hand", 0m, 50m, 100m)));
        await Assert.ThrowsAsync<PostgresException>(() => Execute(Insert(tenant, ratingId, Guid.NewGuid(), "Hand", 100m, 50m, -1m)));

        await using var blocked = api.Services.CreateAsyncScope();
        var migrator = blocked.ServiceProvider.GetRequiredService<FloorDbContext>().GetService<IMigrator>();
        await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("20261026102244_OutboxTenantScope"));
    }

    private static Task<HttpResponseMessage> Hand(HttpClient client, Guid ratingId, Guid requestId, string terminal, decimal bet, decimal delta)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/floor/ratings/{ratingId}/hands")
        {
            Content = JsonContent.Create(new { requestId, bet, chipDelta = delta, reasonCode = "HAND" }),
        };
        message.Headers.Add("X-Terminal", terminal);
        return client.SendAsync(message);
    }

    private async Task<(Guid Tenant, Guid RatingId, Guid RequestId)> SeedEntry()
    {
        var tenant = Guid.NewGuid();
        var table = Guid.NewGuid();
        var rating = Guid.NewGuid();
        var request = Guid.NewGuid();
        await Execute($@"INSERT INTO gaming_floor.ratings (id, tenant_id, player_id, table_id, table_code, currency, house_edge_percent, hands_per_hour, started_at, started_by,
                opening_chips, chips_in_front, total_bet, hand_count, hand_result)
            VALUES ('{rating}', '{tenant}', '{Guid.NewGuid()}', '{table}', 'T1', 'TRY', 2, 60, now(), '{Guid.NewGuid()}', 100, 150, 100, 1, 50)");
        await Execute(Insert(tenant, rating, request, "Hand", 100m, 50m, 150m));
        return (tenant, rating, request);
    }

    private static string Insert(Guid tenant, Guid rating, Guid request, string kind, decimal bet, decimal delta, decimal after) =>
        $@"INSERT INTO gaming_floor.chip_entries (tenant_id, request_id, id, rating_id, kind, bet, chip_delta, chips_after, total_bet_after, hand_number, actor_id, terminal, reason_code, correlation_id, at)
           VALUES ('{tenant}', '{request}', '{Guid.NewGuid()}', '{rating}', '{kind}', {bet}, {delta}, {after}, {bet}, 1, '{Guid.NewGuid()}', 'TAB', 'HAND', '{Guid.NewGuid()}', now())";

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private sealed record IdResponse(Guid Id);
}

/// <summary>Kendi veritabanında (kayıt yok): Spec 027 migration'ı Up → Down → Up çalışır.</summary>
public sealed class InspectorMigrationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Inspector_migration_rolls_back_and_forward_without_chip_entries()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<FloorDbContext>().GetService<IMigrator>();

        await migrator.MigrateAsync("20261026102244_OutboxTenantScope");
        await migrator.MigrateAsync();

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_trigger WHERE tgname IN ('chip_entries_append_only', 'chip_entries_tenant')", connection);
        Assert.Equal(2L, (long)(await command.ExecuteScalarAsync())!);
    }
}
