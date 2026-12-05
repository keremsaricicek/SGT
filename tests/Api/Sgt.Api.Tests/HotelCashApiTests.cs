using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.HotelCash;
using Sgt.Modules.Hotel.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Otel folio nakit tahsilat/iade Finance tüketicisi: açık vardiyaya yazılır, yoksa bekler ve kaybolmaz; DB tetikleyicileri kaydı korur.</summary>
public sealed class HotelCashApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    [Fact]
    public async Task Cash_payment_and_refund_follow_the_open_shift_or_wait_pending_and_are_applied_once()
    {
        var (withShift, withUser, shiftId) = await Cashier(openShift: true, "HC-A");
        var (noShift, noUser, _) = await Cashier(openShift: false, "HC-B");
        var paid = Guid.NewGuid();
        var pendingPayment = Guid.NewGuid();
        var refund = Guid.NewGuid();

        await Deliver(Received(withUser, paid, "Cash", 100m));
        await Deliver(Received(noUser, pendingPayment, "Cash", 70m, deposit: true));
        await Deliver(Received(withUser, Guid.NewGuid(), "Card", 999m)); // kart: Finance çekmecesi hareketi değil
        await Deliver(Refunded(withUser, refund, "Cash", 30m));

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        var paidId = HotelCashIds.For(ApiFactory.Tenant, Modules.Finance.Domain.HotelCashKind.Receipt, paid);
        var pendingId = HotelCashIds.For(ApiFactory.Tenant, Modules.Finance.Domain.HotelCashKind.Receipt, pendingPayment);
        var refundId = HotelCashIds.For(ApiFactory.Tenant, Modules.Finance.Domain.HotelCashKind.Refund, refund);
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.hotel_cash_movements WHERE id = '{paidId}' AND status = 'Applied' AND shift_id = '{shiftId}'"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.hotel_cash_movements WHERE id = '{pendingId}' AND status = 'Pending' AND is_deposit"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{paidId}' AND type = 'HotelCashReceipt'"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{refundId}' AND type = 'HotelCashRefund'"));
        Assert.Equal(0L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{pendingId}'"));
        var summary = (await withShift.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shiftId}"))!;
        Assert.Equal(10_070m, summary.Balances.Single(b => b.Instrument == "Cash" && b.Currency == "TRY").Expected);

        // Bekleyen kayıt görünür; kasiyer açık vardiyasına uygular, tekrar aynı sonucu verir, başka vardiyada uygulanmışsa çakışır.
        var pending = (await noShift.GetFromJsonAsync<HotelCashPage>("/api/v1/hotel-cash?status=Pending"))!;
        Assert.Contains(pending.Items, i => i.Id == pendingId && i.Amount == 70m && i.IsDeposit);
        var opened = await noShift.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 5_000m } }, reasonCode = "SHIFT_START" });
        var shift2 = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            noShift.PostAsJsonAsync($"/api/v1/hotel-cash/{pendingId}/apply", new { shiftId = shift2, reasonCode = "HOTEL_CASH" })));
        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NoContent, (await noShift.PostAsJsonAsync($"/api/v1/hotel-cash/{pendingId}/apply", new { shiftId = shift2, reasonCode = "HOTEL_CASH" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await noShift.PostAsJsonAsync($"/api/v1/hotel-cash/{paidId}/apply", new { shiftId = shift2, reasonCode = "HOTEL_CASH" })).StatusCode);
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{pendingId}' AND shift_id = '{shift2}'"));

        // Kayıt silinemez, uygulanmış karar geri alınamaz, tutar değişmez; eşleşen kayıt olmadan hotel türünde çekmece hareketi yazılamaz.
        await AssertRejected(connection, $"DELETE FROM finance.hotel_cash_movements WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.hotel_cash_movements SET status = 'Pending', shift_id = NULL, resolved_at = NULL WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.hotel_cash_movements SET amount = 1 WHERE id = '{paidId}'");
        await AssertRejected(connection, $"INSERT INTO finance.cage_transactions (id, tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at) SELECT gen_random_uuid(), tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at FROM finance.cage_transactions WHERE id = '{paidId}'");
        await AssertRejected(connection, $"INSERT INTO finance.hotel_cash_movements (tenant_id, id, kind, source_id, folio_id, is_deposit, currency, amount, actor_id, terminal, reason_code, correlation_id, occurred_at, received_at, status) SELECT tenant_id, gen_random_uuid(), kind, source_id, folio_id, is_deposit, currency, amount, actor_id, terminal, reason_code, correlation_id, occurred_at, received_at, status FROM finance.hotel_cash_movements WHERE id = '{paidId}'"); // aynı ödeme için ikinci kayıt (UNIQUE kaynak)
        Assert.Equal(2L, await Count(connection, $"SELECT count(*) FROM finance.outbox_messages WHERE type LIKE '%HotelCashMovementChangedV1%' AND payload::text LIKE '%{pendingId}%'"));
    }

    private async Task Deliver(HotelPaymentReceivedV1 e)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IIntegrationEventHandler<HotelPaymentReceivedV1>>().OfType<HotelPaymentReceivedCashConsumer>().Single().Handle(e, default);
    }

    private async Task Deliver(HotelPaymentRefundedV1 e)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IIntegrationEventHandler<HotelPaymentRefundedV1>>().OfType<HotelPaymentRefundedCashConsumer>().Single().Handle(e, default);
    }

    private static HotelPaymentReceivedV1 Received(UserId actor, Guid paymentId, string method, decimal amount, bool deposit = false) =>
        new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, Audit(actor), Guid.NewGuid(), paymentId, method, "TRY", amount, deposit, "TRY", amount, 1m);

    private static HotelPaymentRefundedV1 Refunded(UserId actor, Guid reversalId, string method, decimal amount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, Audit(actor), Guid.NewGuid(), Guid.NewGuid(), reversalId, method, "TRY", amount, "TRY", amount);

    private static AuditContext Audit(UserId actor) => new(actor, "OTEL-1", ReasonCode.Of("HOTEL"), Guid.NewGuid());

    private async Task<(HttpClient Client, UserId User, Guid ShiftId)> Cashier(bool openShift, string terminal)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, "cage.shift:open", "cage.summary:view", "cage.hotel_cash:view", "cage.hotel_cash:apply");
        var client = api.ClientFor(user);
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", terminal);
        var shift = Guid.Empty;
        if (openShift)
        {
            var opened = await client.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 10_000m } }, reasonCode = "SHIFT_START" });
            shift = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        }

        return (client, user, shift);
    }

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
