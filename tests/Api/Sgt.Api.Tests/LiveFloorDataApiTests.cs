using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Reporting.Application.Live;

namespace Sgt.Api.Tests;

/// <summary>Spec 030 KK1/KK4: canlı salon verisi GamingFloor sözleşmesinden gelir (ayrı host: rapor önbelleği temiz başlar).</summary>
public sealed class LiveFloorDataApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Live_floor_shows_open_table_players_chips_and_slot_counts_from_gaming_floor()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create", "live.tables:define", "live.table_session:open", "live.rating:start", "report.live_floor:view",
            "slot.machines_setup:define", "slot.manual_entry:enter", "live.devices:register");
        var code = $"lf-{Guid.NewGuid():N}"[..10];
        var table = await admin.PostAsJsonAsync("/api/v1/floor/tables", new
        {
            code, gameType = "Blackjack", currency = "TRY", minBet = 100m, maxBet = 10_000m, houseEdgePercent = 2m, handsPerHour = 60, reasonCode = "SETUP",
        });
        var tableId = (await table.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var closedCode = $"lc-{Guid.NewGuid():N}"[..10];
        await admin.PostAsJsonAsync("/api/v1/floor/tables", new
        {
            code = closedCode, gameType = "Roulette", currency = "TRY", minBet = 100m, maxBet = 10_000m, houseEdgePercent = 2.7m, handsPerHour = 40, reasonCode = "SETUP",
        });
        await admin.PostAsJsonAsync($"/api/v1/floor/tables/{tableId}/open", new { reasonCode = "OPEN", openingStock = 100_000m });
        var player = (await (await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Canli", lastName = "Salon", birthDate = "1980-02-02", nationality = "GB", documentType = "Passport",
            documentNumber = $"L{Guid.NewGuid():N}"[..10], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<Sgt.Modules.CasinoPlayer.Application.Profile.PlayerRegistered>())!;
        var terminal = $"TAB-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var registration = (await (await admin.PostAsJsonAsync("/api/v1/floor/terminals", new { code = terminal, kind = "Tablet", reasonCode = "SETUP" }))
            .Content.ReadFromJsonAsync<Sgt.Modules.GamingFloor.Application.Terminals.TerminalRegistration>())!;
        var start = new HttpRequestMessage(HttpMethod.Post, "/api/v1/floor/ratings")
        {
            Content = JsonContent.Create(new { tableId, playerId = player.PlayerId, seat = 3, openingChips = 5_000m, reasonCode = "RATE" }),
        };
        start.Headers.Add("X-Terminal", terminal);
        start.Headers.Add("X-Terminal-Key", registration.DeviceKey);
        var rating = await admin.SendAsync(start);
        Assert.Equal(HttpStatusCode.Created, rating.StatusCode);

        var asset = $"L-{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        await admin.PostAsJsonAsync("/api/v1/floor/slots", new { assetNumber = asset, area = "S1", manufacturer = "IGT", model = "S", denomination = 0.05m, currency = "TRY", reasonCode = "SETUP" });
        var now = DateTimeOffset.UtcNow;
        foreach (var (minutes, coinIn, reference) in new[] { (-5, 1_000m, "l-1"), (-2, 1_500m, "l-2") })
        {
            var entered = await admin.PostAsJsonAsync("/api/v1/floor/slots/readings", new
            {
                assetNumber = asset, readAt = now.AddMinutes(minutes), coinIn, coinOut = 0m, jackpot = 0m, gamesPlayed = (long)coinIn, isReset = false, reference, reasonCode = "METERS",
            });
            Assert.Equal(HttpStatusCode.NoContent, entered.StatusCode);
        }

        var view = (await admin.GetFromJsonAsync<LiveFloorView>("/api/v1/reports/live-floor?pageSize=100"))!;

        Assert.True(view.FloorAvailable);
        var row = Assert.Single(view.TablePage.Items, t => string.Equals(t.TableCode, code, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, row.Players);
        Assert.Equal(5_000m, row.ChipsInFront);
        Assert.DoesNotContain(view.TablePage.Items, t => string.Equals(t.TableCode, closedCode, StringComparison.OrdinalIgnoreCase));
        Assert.True(view.Slots.Playing >= 1);
        Assert.Equal(view.Slots.Total, view.Slots.Playing + view.Slots.Idle + view.Slots.Offline);
    }

    private sealed record IdResponse(Guid Id);
}
