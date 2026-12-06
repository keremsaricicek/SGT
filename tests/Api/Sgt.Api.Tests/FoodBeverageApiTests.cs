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
    public async Task Closed_tab_comp_payment_is_corrected_by_four_eyes_reversal_releasing_comp_without_touching_the_tab()
    {
        var (waiter, manager, admin) = await Staff();
        var (outlet, burger, _) = await Setup(admin);
        var player = await Register();
        await GiveFoodComp(player, 100m);
        var tab = Guid.NewGuid();
        var payment = Guid.NewGuid();
        await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 5", currency = "TRY", reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = burger, quantity = 1, reasonCode = "FB" });
        var close = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = payment, method = "Comp", amount = 100m, playerId = player } }, reasonCode = "FB" });
        Assert.Equal(HttpStatusCode.NoContent, close.StatusCode);

        var request = Guid.NewGuid();
        var open = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/payments/{payment}/corrections", new { requestId = request, note = "Yanlış oyuncuya comp", reasonCode = "FB" });
        var noPermission = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/payment-corrections/{request}/decision", new { approve = true, reasonCode = "FB" });
        var overspend = await Spend(waiter, outlet, burger, player);
        var approved = await manager.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/payment-corrections/{request}/decision", new { approve = true, reasonCode = "FB" });
        var again = await manager.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/payment-corrections/{request}/decision", new { approve = true, reasonCode = "FB" });
        var released = await Spend(waiter, outlet, burger, player);

        Assert.Equal(HttpStatusCode.Created, open.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noPermission.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, overspend.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.True(again.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest, again.StatusCode.ToString());
        Assert.Equal(HttpStatusCode.NoContent, released.StatusCode);
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.outbox_messages WHERE type LIKE '%FbPaymentCorrectedV1%' AND payload::text LIKE '%{tab}%'"));

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await AssertRejected(connection, $"UPDATE fb.payment_corrections SET note = 'x' WHERE id = '{request}'");
        await AssertRejected(connection, $"DELETE FROM fb.payment_corrections WHERE id = '{request}'");
        await AssertRejected(connection, $"UPDATE fb.tabs SET place = 'X' WHERE id = '{tab}'");
    }

    private static async Task<HttpResponseMessage> Spend(HttpClient waiter, Guid outlet, Guid burger, Guid player)
    {
        var tab = Guid.NewGuid();
        await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 6", currency = "TRY", reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = burger, quantity = 1, reasonCode = "FB" });
        return await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "Comp", amount = 100m, playerId = player } }, reasonCode = "FB" });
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

    [Fact]
    public async Task Client_movement_with_a_guessed_sale_movement_id_cannot_block_closing_the_tab()
    {
        var (waiter, _, admin) = await Staff();
        var (outlet, burger, meat) = await Setup(admin);
        var tab = Guid.NewGuid();
        await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 1", currency = "TRY", reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = burger, quantity = 1, reasonCode = "FB" });

        // Eski sürümde satış hareketi kimliği (adisyon, malzeme) SHA256 özetinden türetiliyordu; istemci aynı kimliği önceden alabiliyordu.
        Span<byte> data = stackalloc byte[32];
        tab.TryWriteBytes(data[..16]);
        meat.TryWriteBytes(data[16..]);
        var guessed = new Guid(System.Security.Cryptography.SHA256.HashData(data)[..16]);
        var receipt = await admin.PostAsJsonAsync("/api/v1/fb/stock/receipts", new { movementId = guessed, stockItemId = meat, quantity = 1m, note = "Tuzak", reasonCode = "FB" });
        var close = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "Cash", amount = 100m } }, reasonCode = "FB" });

        Assert.Equal(HttpStatusCode.Created, receipt.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, close.StatusCode);
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.stock_movements WHERE kind = 'Sale' AND source_id = '{tab}'"));
        var items = await waiter.GetFromJsonAsync<List<StockItemView>>("/api/v1/fb/stock/items");
        Assert.Equal(10m + 1m - 0.150m, items!.Single(i => i.Id == meat).Balance);
    }

    [Fact]
    public async Task Lines_and_voids_store_terminal_reason_and_correlation()
    {
        var (waiter, manager, admin) = await Staff();
        var (outlet, burger, _) = await Setup(admin);
        var (tab, line, request) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 2", currency = "TRY", reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = line, menuItemId = burger, quantity = 1, reasonCode = "FB_LINE" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/voids", new { requestId = request, lineId = line, note = "Yanlış", reasonCode = "FB_VOID" });
        await manager.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/voids/{request}/decision", new { approve = true, reasonCode = "FB_OK" });

        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.tab_lines WHERE id = '{line}' AND terminal = 'TEST-PC' AND reason_code = 'FB_LINE' AND correlation_id <> '00000000-0000-0000-0000-000000000000'"));
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.tab_lines WHERE reverses_line_id = '{line}' AND terminal = 'TEST-PC' AND reason_code = 'FB_OK'"));
        Assert.Equal(1, await Count(
            $@"SELECT count(*) FROM fb.void_requests WHERE id = '{request}' AND request_terminal = 'TEST-PC' AND request_reason_code = 'FB_VOID' AND request_correlation_id IS NOT NULL
               AND decision_terminal = 'TEST-PC' AND decision_reason_code = 'FB_OK' AND decision_correlation_id IS NOT NULL"));
    }

    [Fact]
    public async Task Room_reference_must_have_a_valid_format()
    {
        var (waiter, _, admin) = await Staff();
        var (outlet, burger, _) = await Setup(admin);
        var tab = Guid.NewGuid();
        await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 3", currency = "TRY", reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = burger, quantity = 1, reasonCode = "FB" });

        foreach (var bad in new[] { "<script>", new string('9', 21), "-1" })
        {
            var response = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "RoomCharge", amount = 100m, roomReference = bad } }, reasonCode = "FB" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(0, await Count($"SELECT count(*) FROM fb.tab_payments WHERE tab_id = '{tab}'"));
    }

    [Fact]
    public async Task Database_refuses_lines_and_payments_on_closed_tabs_and_oversized_reversals()
    {
        var (waiter, _, admin) = await Staff();
        var (outlet, burger, _) = await Setup(admin);
        var (tab, line) = (Guid.NewGuid(), Guid.NewGuid());
        await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 5", currency = "TRY", reasonCode = "FB" });
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = line, menuItemId = burger, quantity = 2, reasonCode = "FB" });
        var insertLine = (string id, string qty, string reverses) => $@"INSERT INTO fb.tab_lines (tenant_id, id, tab_id, menu_item_id, name, quantity, unit_price, tax_rate_percent, reverses_line_id, added_by, at, terminal, reason_code, correlation_id)
            SELECT tenant_id, '{id}', tab_id, menu_item_id, name, {qty}, unit_price, tax_rate_percent, {reverses}, added_by, now(), 'T', 'R', gen_random_uuid() FROM fb.tab_lines WHERE id = '{line}'";

        // Açık adisyonda orijinalden büyük ters kalem reddedilir.
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await AssertRejected(connection, insertLine(Guid.NewGuid().ToString(), "-5", $"'{line}'"));

        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = Guid.NewGuid(), method = "Cash", amount = 200m } }, reasonCode = "FB" });

        await AssertRejected(connection, insertLine(Guid.NewGuid().ToString(), "1", "NULL"));
        await AssertRejected(connection, $@"INSERT INTO fb.tab_payments (tenant_id, id, tab_id, method, currency, amount) SELECT tenant_id, gen_random_uuid(), id, 'Cash', 'TRY', 5 FROM fb.tabs WHERE id = '{tab}'");
    }

    [Fact]
    public async Task Recipe_versions_are_kept_with_foreign_keys_and_cannot_be_rewritten()
    {
        var (_, _, admin) = await Staff();
        var (_, burger, meat) = await Setup(admin);
        var bun = Guid.NewGuid();
        await admin.PostAsJsonAsync("/api/v1/fb/stock/items", new { itemId = bun, name = "Ekmek", unit = "adet", reasonCode = "FB" });
        await admin.PutAsJsonAsync($"/api/v1/fb/recipes/{burger}", new { lines = new[] { new { stockItemId = bun, quantity = 1m } }, reasonCode = "FB" });

        var current = await admin.GetFromJsonAsync<RecipeView>($"/api/v1/fb/recipes/{burger}");

        Assert.Equal(bun, Assert.Single(current!.Lines).StockItemId);
        Assert.Equal(2, await Count($"SELECT count(DISTINCT version) FROM fb.recipe_lines WHERE menu_item_id = '{burger}'"));
        Assert.Equal(1, await Count($"SELECT count(*) FROM fb.recipe_lines WHERE menu_item_id = '{burger}' AND stock_item_id = '{meat}'"));
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await AssertRejected(connection, $"UPDATE fb.recipe_lines SET quantity = 9 WHERE menu_item_id = '{burger}'");
        await AssertRejected(connection, $"DELETE FROM fb.recipe_lines WHERE menu_item_id = '{burger}'");
        await AssertRejected(connection, $"INSERT INTO fb.recipe_lines (tenant_id, menu_item_id, stock_item_id, version, quantity) SELECT tenant_id, menu_item_id, gen_random_uuid(), 3, 1 FROM fb.recipe_lines WHERE menu_item_id = '{burger}' LIMIT 1");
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
        await TestRoles.GrantTo(root, waiter, "fb.tabs:open", "fb.tabs:add_line", "fb.tabs:assign", "fb.tabs:close", "fb.tabs:void_request", "fb.tabs:correct_payment", "fb.tabs:view", "fb.menu:view", "fb.stock:view");
        await TestRoles.GrantTo(root, manager, "fb.tabs:void_approve", "fb.tabs:approve_payment_correction");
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
