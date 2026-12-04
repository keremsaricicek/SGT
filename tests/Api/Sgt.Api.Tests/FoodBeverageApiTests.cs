using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.FoodBeverage.Application.Stock;
using Sgt.Modules.FoodBeverage.Application.Tabs;

namespace Sgt.Api.Tests;

/// <summary>F&amp;B menü, adisyon, stok, comp ve nakit olayları (Spec 031–033): gerçek host + PostgreSQL.</summary>
public sealed class FoodBeverageApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    [Fact]
    public async Task Tab_flow_void_close_with_cash_comp_room_emits_events_consumes_stock_and_is_append_only()
    {
        var (waiter, manager, admin) = await Staff();
        var (outlet, burger, meat) = await Setup(admin);
        var player = await Register();
        await GiveFoodComp(player, 100m);
        var tab = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Created, (await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 4", currency = "TRY", reasonCode = "FB" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 4", currency = "TRY", reasonCode = "FB" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 9", currency = "TRY", reasonCode = "FB" })).StatusCode);
        var line = Guid.NewGuid();
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = line, menuItemId = burger, quantity = 3, reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = line, menuItemId = burger, quantity = 3, reasonCode = "FB" });
        var line2 = Guid.NewGuid();
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = line2, menuItemId = burger, quantity = 1, reasonCode = "FB" });

        var request = Guid.NewGuid();
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/voids", new { requestId = request, lineId = line2, note = "Yanlış", reasonCode = "FB" });
        var self = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/voids/{request}/decision", new { approve = true, reasonCode = "FB" });
        var blocked = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "Cash", amount = 300m } }, reasonCode = "FB" });
        var approve = await manager.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/voids/{request}/decision", new { approve = true, reasonCode = "FB" });
        var place = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/place", new { place = "Slot 12-03", reasonCode = "FB" });
        var view = await waiter.GetFromJsonAsync<TabView>($"/api/v1/fb/tabs/{tab}");

        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, place.StatusCode);
        Assert.Equal(300m, view!.Total);
        Assert.Equal(3, view.Lines.Count);
        Assert.Equal("Slot 12-03", view.Place);

        var cash = Guid.NewGuid();
        var payments = new object[]
        {
            new { paymentId = cash, method = "Cash", amount = 100m },
            new { paymentId = Guid.NewGuid(), method = "Comp", amount = 100m, playerId = player },
            new { paymentId = Guid.NewGuid(), method = "RoomCharge", amount = 100m, roomReference = "Oda 205" },
        };
        var close = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments, reasonCode = "FB" });
        var again = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments, reasonCode = "FB" });
        var different = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "Cash", amount = 300m } }, reasonCode = "FB" });

        Assert.Equal(HttpStatusCode.NoContent, close.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, different.StatusCode);
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.outbox_messages WHERE type LIKE '%FbCashReceivedV1%' AND payload::text LIKE '%{tab}%'"));
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.outbox_messages WHERE type LIKE '%FbCompRedeemedV1%' AND payload::text LIKE '%{tab}%'"));
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.outbox_messages WHERE type LIKE '%FbRoomChargeRequestedV1%' AND payload::text LIKE '%{tab}%'"));
        Assert.True(await Count($"SELECT count(*) FROM fb.outbox_messages WHERE type LIKE '%FbTabChangedV1%' AND payload::text LIKE '%{tab}%'") >= 7);

        var items = await waiter.GetFromJsonAsync<List<StockItemView>>("/api/v1/fb/stock/items");
        Assert.Equal(10m - 0.450m, items!.Single(i => i.Id == meat).Balance);
        var movements = await waiter.GetFromJsonAsync<MovementPage>($"/api/v1/fb/stock/items/{meat}/movements");
        Assert.Contains(movements!.Items, m => m.Kind == "Sale" && m.SourceId == tab);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await AssertRejected(connection, $"UPDATE fb.tab_lines SET quantity = 9 WHERE id = '{line}'");
        await AssertRejected(connection, $"DELETE FROM fb.tab_lines WHERE id = '{line}'");
        await AssertRejected(connection, $"UPDATE fb.tab_payments SET amount = 1 WHERE id = '{cash}'");
        await AssertRejected(connection, $"DELETE FROM fb.tab_payments WHERE id = '{cash}'");
        await AssertRejected(connection, $"UPDATE fb.tabs SET place = 'X' WHERE id = '{tab}'");
        await AssertRejected(connection, $"DELETE FROM fb.tabs WHERE id = '{tab}'");
        await AssertRejected(connection, $"UPDATE fb.stock_movements SET quantity = 1 WHERE stock_item_id = '{meat}'");
        await AssertRejected(connection, $"DELETE FROM fb.stock_movements WHERE stock_item_id = '{meat}'");
        await AssertRejected(connection, $"UPDATE fb.void_requests SET note = 'x' WHERE id = '{request}'");
        await AssertRejected(connection, $"UPDATE fb.stock_items SET balance = balance + 1 WHERE id = '{meat}'");
    }

    [Fact]
    public async Task Comp_payment_cannot_exceed_remaining_food_comp_even_in_parallel()
    {
        var (waiter, _, admin) = await Staff();
        var (outlet, burger, _) = await Setup(admin);
        var player = await Register();
        await GiveFoodComp(player, 100m);
        var tabs = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var tab = Guid.NewGuid();
            tabs.Add(tab);
            await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = $"Masa {i}", currency = "TRY", reasonCode = "FB" });
            await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = burger, quantity = 1, reasonCode = "FB" });
        }

        var results = await Task.WhenAll(tabs.Select(t => waiter.PostAsJsonAsync(
            $"/api/v1/fb/tabs/{t}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "Comp", amount = 100m, playerId = player } }, reasonCode = "FB" })));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Permissions_are_enforced_and_menu_validation_returns_problems()
    {
        var (waiter, _, admin) = await Staff();
        var nobody = UserId.New();
        await api.AddUser(nobody);
        var none = api.ClientFor(nobody);

        Assert.Equal(HttpStatusCode.Forbidden, (await none.GetAsync("/api/v1/fb/menu")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiter.PostAsJsonAsync("/api/v1/fb/menu", new { itemId = Guid.NewGuid(), name = "x", category = "y", currency = "TRY", price = 5m, taxRatePercent = 0m, reasonCode = "FB" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/fb/menu", new { itemId = Guid.NewGuid(), name = "x", category = "y", currency = "TRY", price = 0m, taxRatePercent = 0m, reasonCode = "FB" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/fb/outlets", new { outletId = Guid.NewGuid(), code = "ODA", name = "Oda servisi", kind = "RoomService", reasonCode = "FB" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await waiter.GetAsync($"/api/v1/fb/tabs/{Guid.NewGuid()}")).StatusCode);
    }

    private async Task<(HttpClient Waiter, HttpClient Manager, HttpClient Admin)> Staff()
    {
        var waiter = UserId.New();
        var manager = UserId.New();
        var admin = UserId.New();
        foreach (var u in new[] { waiter, manager, admin })
        {
            await api.AddUser(u);
        }

        var root = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.GrantTo(root, waiter, "fb.tabs:open", "fb.tabs:add_line", "fb.tabs:assign", "fb.tabs:close", "fb.tabs:void_request", "fb.tabs:view", "fb.menu:view", "fb.stock:view");
        await TestRoles.GrantTo(root, manager, "fb.tabs:void_approve");
        await TestRoles.GrantTo(root, admin, "fb.outlets:define", "fb.menu:define", "fb.stock:receive", "fb.recipes:define", "fb.stock:view");
        return (api.ClientFor(waiter), api.ClientFor(manager), api.ClientFor(admin));
    }

    private static async Task<(Guid Outlet, Guid Burger, Guid Meat)> Setup(HttpClient admin)
    {
        var (outlet, burger, meat) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/fb/outlets", new { outletId = outlet, code = $"B{Guid.NewGuid():N}"[..10], name = "Casino Bar", kind = "CasinoBar", reasonCode = "FB" })).StatusCode);
        await admin.PostAsJsonAsync("/api/v1/fb/menu", new { itemId = burger, name = "Burger", category = "Yemek", currency = "TRY", price = 100m, taxRatePercent = 10m, reasonCode = "FB" });
        await admin.PostAsJsonAsync("/api/v1/fb/stock/items", new { itemId = meat, name = "Köfte", unit = "kg", reasonCode = "FB" });
        await admin.PostAsJsonAsync("/api/v1/fb/stock/receipts", new { movementId = Guid.NewGuid(), stockItemId = meat, quantity = 10m, note = "Kabul", reasonCode = "FB" });
        var recipe = await admin.PutAsJsonAsync($"/api/v1/fb/recipes/{burger}", new { lines = new[] { new { stockItemId = meat, quantity = 0.150m } }, reasonCode = "FB" });
        Assert.Equal(HttpStatusCode.NoContent, recipe.StatusCode);
        return (outlet, burger, meat);
    }

    private async Task<Guid> Register()
    {
        var root = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(root, "player.profile:create");
        var response = await root.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Fb", lastName = "Oyuncu", birthDate = "1975-03-03", nationality = "TR", documentType = "NationalId",
            documentNumber = $"F{Guid.NewGuid():N}"[..11], reasonCode = "NEW_PLAYER",
        });
        return (await response.Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;
    }

    private async Task GiveFoodComp(Guid player, decimal amount)
    {
        var host = UserId.New();
        await api.AddUser(host);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), host, "loyalty.comp:give");
        var give = await api.ClientFor(host).PostAsJsonAsync(
            "/api/v1/loyalty/direct-comps", new { compId = Guid.NewGuid(), playerId = player, kind = "Food", currency = "TRY", amount, text = "Yemek", reasonCode = "COMP" });
        Assert.Equal(HttpStatusCode.Created, give.StatusCode);
    }

    private async Task<long> Count(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
