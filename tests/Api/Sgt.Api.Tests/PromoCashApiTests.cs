using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.PromoCash;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Turnuva/free play Finance tüketicileri gerçek PostgreSQL'de: giriş açık vardiyaya, çıkış farklı kasiyerle; DB tetikleyicileri kaydı korur.</summary>
public sealed class PromoCashApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    [Fact]
    public async Task Entry_fee_prize_and_free_play_follow_shift_rules_four_eyes_and_db_guards()
    {
        var (cashier, cashierUser, shiftId) = await Cashier("PC-A");
        var (other, _, otherShift) = await Cashier("PC-B");
        var tournament = Guid.NewGuid();
        var registration = Guid.NewGuid();
        var coupon = Guid.NewGuid();

        await Deliver<TournamentEntryFeeCollectedV1, TournamentEntryFeeCollectedCashConsumer>(
            new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, Audit(cashierUser), tournament, registration, Guid.NewGuid(), "TRY", 400m));
        await Deliver<TournamentPrizeAwardedV1, TournamentPrizeAwardedCashConsumer>(
            new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, Audit(cashierUser), tournament, 1, Guid.NewGuid(), "TRY", 250m));
        await Deliver<FreePlayRedeemedV1, FreePlayRedeemedCostConsumer>(
            new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, Audit(cashierUser), coupon, Guid.NewGuid(), Guid.NewGuid(), "EUR", 10m, 40m, 400m));

        var feeId = PromoCashIds.For(ApiFactory.Tenant, PromoCashKind.EntryFee, registration);
        var prizeId = PromoCashIds.For(ApiFactory.Tenant, PromoCashKind.Prize, PromoCashIds.PrizeSource(tournament, 1));
        var freeId = PromoCashIds.For(ApiFactory.Tenant, PromoCashKind.FreePlay, coupon);
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.promo_cash_movements WHERE id = '{feeId}' AND status = 'Applied' AND shift_id = '{shiftId}'"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{feeId}' AND type = 'TournamentEntryFee'"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.promo_cash_movements WHERE id = '{prizeId}' AND status = 'Pending'"));
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.promo_cash_movements WHERE id = '{freeId}' AND status = 'Applied' AND shift_id IS NULL AND try_amount = 400"));
        Assert.Equal(0L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id IN ('{prizeId}','{freeId}')"));

        // Ödülü olayı başlatan kasiyer uygulayamaz (dört göz); farklı kasiyer uygular, tekrar aynı sonuç, başka vardiya çakışır.
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/v1/promo-cash/{prizeId}/apply", new { shiftId, reasonCode = "PROMO_CASH" })).StatusCode);
        // Başkasının vardiyasına uygulama: 403 (vardiya sahibi değil); kayıt Pending kalır.
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync($"/api/v1/promo-cash/{prizeId}/apply", new { shiftId, reasonCode = "PROMO_CASH" })).StatusCode);
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.promo_cash_movements WHERE id = '{prizeId}' AND status = 'Pending'"));
        var applies = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => other.PostAsJsonAsync($"/api/v1/promo-cash/{prizeId}/apply", new { shiftId = otherShift, reasonCode = "PROMO_CASH" })));
        Assert.All(applies, r => Assert.True(r.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(applies, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsJsonAsync($"/api/v1/promo-cash/{prizeId}/apply", new { shiftId = otherShift, reasonCode = "PROMO_CASH" })).StatusCode);
        Assert.Equal(1L, await Count(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{prizeId}' AND shift_id = '{otherShift}' AND type = 'TournamentPrizePayout'"));
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync($"/api/v1/promo-cash/{feeId}/apply", new { shiftId = otherShift, reasonCode = "PROMO_CASH" })).StatusCode);

        // Liste tenant kapsamlı, tür filtreli; geçersiz filtre 400.
        var page = (await other.GetFromJsonAsync<PromoCashPage>("/api/v1/promo-cash?kind=Prize"))!;
        Assert.Contains(page.Items, i => i.Id == prizeId && i.Status == "Applied");
        Assert.DoesNotContain(page.Items, i => i.Kind != "Prize");
        Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync("/api/v1/promo-cash?kind=Nope")).StatusCode);
        var nobody = UserId.New();
        await api.AddUser(nobody);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.ClientFor(nobody).GetAsync("/api/v1/promo-cash")).StatusCode);

        // Kayıt silinemez, karar geri alınamaz, tutar değişmez; eşleşen kayıt olmadan turnuva türünde çekmece hareketi yazılamaz; ters kayıt yok.
        await AssertRejected(connection, $"DELETE FROM finance.promo_cash_movements WHERE id = '{freeId}'");
        await AssertRejected(connection, $"UPDATE finance.promo_cash_movements SET status = 'Pending', shift_id = NULL, resolved_at = NULL WHERE id = '{prizeId}'");
        await AssertRejected(connection, $"UPDATE finance.promo_cash_movements SET amount = 1 WHERE id = '{feeId}'");
        await AssertRejected(connection, $"INSERT INTO finance.cage_transactions (id, tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at) SELECT gen_random_uuid(), tenant_id, shift_id, type, player_id, amount, currency, rate, actor_id, terminal, reason_code, correlation_id, occurred_at FROM finance.cage_transactions WHERE id = '{feeId}'");
        await AssertRejected(connection, $"INSERT INTO finance.promo_cash_movements (tenant_id, id, kind, source_id, player_id, currency, amount, actor_id, terminal, reason_code, correlation_id, occurred_at, received_at, status) SELECT tenant_id, gen_random_uuid(), kind, source_id, player_id, currency, amount, actor_id, terminal, reason_code, correlation_id, occurred_at, received_at, status FROM finance.promo_cash_movements WHERE id = '{feeId}'");
        await AssertRejected(connection, $"INSERT INTO finance.promo_cash_movements (tenant_id, id, kind, source_id, player_id, currency, amount, actor_id, terminal, reason_code, correlation_id, occurred_at, received_at, status) SELECT tenant_id, gen_random_uuid(), 'Prize', gen_random_uuid(), player_id, currency, 99999999, actor_id, terminal, reason_code, correlation_id, occurred_at, received_at, 'Pending' FROM finance.promo_cash_movements WHERE id = '{feeId}'"); // üst sınır CHECK
    }

    private async Task Deliver<TEvent, TConsumer>(TEvent e)
        where TEvent : IIntegrationEvent
        where TConsumer : class, IIntegrationEventHandler<TEvent>
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IIntegrationEventHandler<TEvent>>().OfType<TConsumer>().Single().Handle(e, default);
    }

    private static AuditContext Audit(UserId actor) => new(actor, "TRN-1", ReasonCode.Of("PROMO"), Guid.NewGuid());

    private async Task<(HttpClient Client, UserId User, Guid ShiftId)> Cashier(string terminal)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, "cage.shift:open", "cage.summary:view", "cage.promo_cash:view", "cage.promo_cash:apply");
        var client = api.ClientFor(user);
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", terminal);
        var opened = await client.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 10_000m } }, reasonCode = "SHIFT_START" });
        return (client, user, (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id);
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
