using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.FbCash;
using Sgt.Modules.Finance.Application.Ports;

namespace Sgt.Api.Tests;

/// <summary>F&amp;B nakit tahsilatı Finance tüketicisi (Spec 033 KK3): açık vardiyaya yazılır, yoksa bekler ve kaybolmaz.</summary>
public sealed class FbCashApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    [Fact]
    public async Task Fb_cash_goes_to_open_shift_drawer_or_waits_pending_visible_and_is_applied_once()
    {
        var outlet = await Setup();
        var (withShift, shiftId) = await Waiter(openShift: true);
        var (noShift, _) = await Waiter(openShift: false);

        var paidToShift = await PayCash(withShift, outlet, 100m);
        var paidPending = await PayCash(noShift, outlet, 100m);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await WaitCount(connection, $"SELECT count(*) FROM finance.fb_cash_receipts WHERE payment_id = '{paidToShift}' AND status = 'Applied' AND shift_id = '{shiftId}'"));
        Assert.Equal(1L, await WaitCount(connection, $"SELECT count(*) FROM finance.fb_cash_receipts WHERE payment_id = '{paidPending}' AND status = 'Pending' AND shift_id IS NULL"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{paidToShift}' AND type = 'FbCashReceipt'"));
        Assert.Equal(0L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{paidPending}'"));

        var summary = (await withShift.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shiftId}"))!;
        Assert.Equal(10_100m, summary.Balances.Single(b => b.Instrument == "Cash" && b.Currency == "TRY").Expected);

        // Bekleyen kayıt görünür; kasiyer açık vardiyasına uygular, tekrar uygulama aynı sonucu verir ve çift nakit girişi yazmaz.
        var pending = (await noShift.GetFromJsonAsync<FbCashReceiptPage>("/api/v1/fb-cash?status=Pending"))!;
        Assert.Contains(pending.Items, i => i.PaymentId == paidPending && i.Amount == 100m);
        var opened = await noShift.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 5_000m } }, reasonCode = "SHIFT_START" });
        var shift2 = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var apply = await noShift.PostAsJsonAsync($"/api/v1/fb-cash/{paidPending}/apply", new { shiftId = shift2, reasonCode = "FB_CASH" });
        var again = await noShift.PostAsJsonAsync($"/api/v1/fb-cash/{paidPending}/apply", new { shiftId = shift2, reasonCode = "FB_CASH" });
        var otherShift = await noShift.PostAsJsonAsync($"/api/v1/fb-cash/{paidToShift}/apply", new { shiftId = shift2, reasonCode = "FB_CASH" });

        Assert.Equal(HttpStatusCode.NoContent, apply.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, otherShift.StatusCode);
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{paidPending}' AND shift_id = '{shift2}'"));
        var applied = (await noShift.GetFromJsonAsync<FbCashReceiptPage>("/api/v1/fb-cash?status=Applied"))!;
        Assert.Contains(applied.Items, i => i.PaymentId == paidPending && i.ShiftId == shift2);
        Assert.Equal(2L, await WaitCount(connection, $"SELECT count(*) FROM finance.outbox_messages WHERE type LIKE '%FbCashReceiptChangedV1%' AND payload::text LIKE '%{paidPending}%'", 2));

        // Kayıt silinemez, uygulanmış karar geri alınamaz.
        await AssertRejected(connection, $"DELETE FROM finance.fb_cash_receipts WHERE payment_id = '{paidPending}'");
        await AssertRejected(connection, $"UPDATE finance.fb_cash_receipts SET status = 'Pending', shift_id = NULL, resolved_at = NULL WHERE payment_id = '{paidPending}'");
        await AssertRejected(connection, $"UPDATE finance.fb_cash_receipts SET amount = 1 WHERE payment_id = '{paidToShift}'");
    }

    [Fact]
    public async Task Concurrent_apply_loses_with_a_conflict_not_a_trigger_failure()
    {
        var outlet = await Setup();
        var (noShift, _) = await Waiter(openShift: false);
        var payment = await PayCash(noShift, outlet, 100m);
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await WaitCount(connection, $"SELECT count(*) FROM finance.fb_cash_receipts WHERE payment_id = '{payment}' AND status = 'Pending'"));
        var opened = await noShift.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 1_000m } }, reasonCode = "SHIFT_START" });
        var shift = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;

        // İlk uygulayıcı kaydı Pending okur (xmin alır), araya ikinci uygulayıcı girip commit eder.
        await using var scope = api.Services.CreateAsyncScope();
        var receipts = scope.ServiceProvider.GetRequiredService<IFbCashReceiptRepository>();
        var receipt = (await receipts.Get(ApiFactory.Tenant, payment, default))!;
        var audit = new AuditContext(UserId.New(), "T", ReasonCode.Of("FB_CASH"), Guid.NewGuid());
        await receipts.MarkApplied(receipt, shift, audit, DateTimeOffset.UtcNow, default);
        Assert.Equal(HttpStatusCode.NoContent, (await noShift.PostAsJsonAsync($"/api/v1/fb-cash/{payment}/apply", new { shiftId = shift, reasonCode = "FB_CASH" })).StatusCode);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => scope.ServiceProvider.GetRequiredService<IFinanceUnitOfWork>().Commit(default));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{payment}'"));

        // Eşleşen uygulanmış tahsilat kaydı olmadan FbCashReceipt türünde çekmece hareketi DB'de yazılamaz.
        await using var forge = new NpgsqlCommand($"INSERT INTO finance.cage_transactions (id, tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at) SELECT gen_random_uuid(), tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at FROM finance.cage_transactions WHERE id = '{payment}'", connection);
        await Assert.ThrowsAsync<PostgresException>(() => forge.ExecuteNonQueryAsync());
    }

    private async Task<Guid> Setup()
    {
        var admin = UserId.New();
        await api.AddUser(admin);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), admin, "fb.outlets:define", "fb.menu:define");
        var client = api.ClientFor(admin);
        var (outlet, burger) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/fb/outlets", new { outletId = outlet, code = $"C{Guid.NewGuid():N}"[..10], name = "Bar", kind = "CasinoBar", reasonCode = "FB" })).StatusCode);
        await client.PostAsJsonAsync("/api/v1/fb/menu", new { itemId = burger, name = "Burger", category = "Yemek", currency = "TRY", price = 100m, taxRatePercent = 10m, reasonCode = "FB" });
        MenuItem = burger;
        return outlet;
    }

    private Guid MenuItem { get; set; }

    private async Task<(HttpClient Client, Guid ShiftId)> Waiter(bool openShift)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, "fb.tabs:open", "fb.tabs:add_line", "fb.tabs:close", "fb.tabs:view", "fb.menu:view", "cage.shift:open", "cage.summary:view", "cage.fb_cash:apply");
        var client = api.ClientFor(user);
        // Terminal başına tek açık vardiya kuralı: her garson kendi terminalinden çalışır.
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", $"PC-{Guid.NewGuid():N}"[..12]);
        if (!openShift)
        {
            return (client, Guid.Empty);
        }

        var opened = await client.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 10_000m } }, reasonCode = "SHIFT_START" });
        Assert.Equal(HttpStatusCode.Created, opened.StatusCode);
        return (client, (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id);
    }

    private async Task<Guid> PayCash(HttpClient waiter, Guid outlet, decimal amount)
    {
        var (tab, payment) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, (await waiter.PostAsJsonAsync("/api/v1/fb/tabs", new { tabId = tab, outletId = outlet, place = "Masa 1", currency = "TRY", reasonCode = "FB" })).StatusCode);
        await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/lines", new { lineId = Guid.NewGuid(), menuItemId = MenuItem, quantity = 1, reasonCode = "FB" });
        var close = await waiter.PostAsJsonAsync($"/api/v1/fb/tabs/{tab}/close", new { payments = new[] { new { paymentId = payment, method = "Cash", amount } }, reasonCode = "FB" });
        Assert.True(close.IsSuccessStatusCode, await close.Content.ReadAsStringAsync());
        return payment;
    }

    private static Task<long> WaitCount(NpgsqlConnection connection, string sql, long expected = 1) =>
        Eventually.Until(() => Count(connection, sql), n => n >= expected);

    private static async Task<long> Count(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
