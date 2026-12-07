using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Spec 073: TITO bilet yaşam döngüsü; Slot ↔ Finance kasa ödemesi, DB korumaları ve eşzamanlılık gerçek PostgreSQL'de.</summary>
public sealed class TitoApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    private sealed record Redemption(Guid TicketId, string Currency, decimal Amount);

    private sealed record PayoutPage(List<PayoutItem> Items, string? NextCursor);

    private sealed record PayoutItem(Guid Id, string Kind, Guid SourceId, decimal Amount, string Status);

    private sealed record TitoItem(Guid TicketId, string Status, decimal Amount, DateTimeOffset? PaidAt);

    private sealed record Recon(string Currency, decimal Issued, decimal RedeemedAtCage, decimal Outstanding, bool Balanced);

    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private async Task Machine()
    {
        var created = await (await UserWith("slot.inventory:define")).PostAsJsonAsync("/api/v1/slot/machines", new { assetNumber = "TITO-1", location = "S", brand = "D", model = "M", denomination = 0.05m, currency = "TRY", theoreticalHoldPercent = 10m, reasonCode = "SETUP" });
        Assert.True(created.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict, created.StatusCode.ToString());
    }

    private static string Number() => string.Concat(Guid.NewGuid().ToByteArray().Take(9).Select(b => (b % 10).ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static readonly DateTimeOffset IssuedAt = DateTimeOffset.UtcNow.AddMinutes(-2);

    private static object IssueBody(Guid id, string number, decimal amount = 120.75m, int? days = null) =>
        new { ticketId = id, validationNumber = number, assetNumber = "TITO-1", amount, currency = "TRY", issuedAt = IssuedAt, validityDays = days, reasonCode = "TITO_PRINT" };

    [Fact]
    public async Task Ticket_is_issued_redeemed_at_cage_once_paid_from_the_drawer_and_slot_sees_it_redeemed()
    {
        await Machine();
        var operatorUser = await UserWith("slot.tito:issue_manual", "slot.tito:view");
        var cashier = await UserWith("cage.tito:redeem", "cage.tito:view", "cage.handpay:pay", "cage.shift:open", "cage.summary:view");
        var id = Guid.NewGuid();
        var number = Number();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(id, number))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(id, number))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(id, number))).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.Conflict, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(id, number, 5m))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(Guid.NewGuid(), number))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(Guid.NewGuid(), Number(), 100_000.01m))).StatusCode); // bilet başına tavan
        Assert.Equal(HttpStatusCode.BadRequest, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito", new { ticketId = Guid.NewGuid(), validationNumber = Number(), assetNumber = "NOPE-9", amount = 10m, currency = "TRY", issuedAt = IssuedAt, reasonCode = "X" })).StatusCode); // makine yok
        Assert.Equal(HttpStatusCode.Forbidden, (await operatorUser.PostAsJsonAsync("/api/v1/slot/tito/redeem", new { validationNumber = number, reasonCode = "TITO" })).StatusCode);

        var redeem = new { validationNumber = number, reasonCode = "TITO_CAGE" };
        var r1 = await (await cashier.PostAsJsonAsync("/api/v1/slot/tito/redeem", redeem)).Content.ReadFromJsonAsync<Redemption>();
        var r2 = await (await cashier.PostAsJsonAsync("/api/v1/slot/tito/redeem", redeem)).Content.ReadFromJsonAsync<Redemption>();
        Assert.Equal((id, 120.75m), (r1!.TicketId, r1.Amount));
        Assert.Equal(r1, r2);

        // Outbox -> Finance (tüketici doğrudan; aynı olay iki kez gelse de tek ödeme kaydı)
        var requested = new TitoRedemptionRequestedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "SLOT", ReasonCode.Of("TITO_CAGE"), Guid.NewGuid()), id, "TRY", 120.75m);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventHandler<TitoRedemptionRequestedV1>>().OfType<TitoRedemptionRequestedConsumer>().Single();
            await consumer.Handle(requested, default);
            await consumer.Handle(requested with { EventId = Guid.NewGuid() }, default); // yeni olay kimliği: deterministik ödeme kimliği yine tek kayıt
        }

        var shift = (await (await cashier.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 1_000m } }, reasonCode = "SHIFT_START" }))
            .Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var payout = Assert.Single((await cashier.GetFromJsonAsync<PayoutPage>("/api/v1/tito-payouts?status=Pending"))!.Items, p => p.SourceId == id);
        Assert.Equal(("Tito", 120.75m), (payout.Kind, payout.Amount));
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.PostAsJsonAsync($"/api/v1/handpay-payouts/{payout.Id}/pay", new { shiftId = shift, reasonCode = "PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsJsonAsync($"/api/v1/tito-payouts/{payout.Id}/pay", new { shiftId = shift, reasonCode = "PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsJsonAsync($"/api/v1/tito-payouts/{payout.Id}/pay", new { shiftId = shift, reasonCode = "PAY" })).StatusCode);

        await using var db = new NpgsqlConnection(api.ConnectionString);
        await db.OpenAsync();
        Assert.Equal(1L, await Count(db, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{payout.Id}' AND type = 'StaffPayout' AND amount = 120.75 AND shift_id = '{shift}'"));

        var paid = new StaffPayoutChangedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "KASA", ReasonCode.Of("PAY"), Guid.NewGuid()),
            payout.Id, "Tito", id, "Applied", "TRY", 120.75m, "Cash", shift, null);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventHandler<StaffPayoutChangedV1>>().Single(h => h.GetType().Name == "TitoPaidConsumer");
            await consumer.Handle(paid, default);
            await consumer.Handle(paid, default);
        }

        var ticket = (await operatorUser.GetFromJsonAsync<List<TitoItem>>("/api/v1/slot/tito?status=Redeemed"))!.Single(t => t.TicketId == id);
        Assert.NotNull(ticket.PaidAt);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync("/api/v1/slot/tito/redeem", redeem)).StatusCode);

        // DB koruması: silinemez, asıl alan değişmez, geçersiz durum geçişi yok
        await AssertRejected(db, $"DELETE FROM slot.tito_tickets WHERE id = '{id}'");
        await AssertRejected(db, $"UPDATE slot.tito_tickets SET amount = 1 WHERE id = '{id}'");
        await AssertRejected(db, $"UPDATE slot.tito_tickets SET status = 'Issued', paid_at = NULL WHERE id = '{id}'");
    }

    [Fact]
    public async Task Void_is_four_eyes_expire_is_idempotent_and_reconciliation_balances()
    {
        await Machine();
        var op = await UserWith("slot.tito:issue_manual", "slot.tito:view", "slot.tito:void", "slot.tito:expire");
        var approver = await UserWith("slot.tito:void_approve");
        var voided = Guid.NewGuid();
        var expiring = Guid.NewGuid();
        var open = Guid.NewGuid();
        foreach (var (id, days) in new[] { (voided, (int?)null), (expiring, 1), (open, null) })
        {
            Assert.Equal(HttpStatusCode.Created, (await op.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(id, Number(), 100m, days))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync($"/api/v1/slot/tito/{voided}/void-requests", new { note = "Çift basım", reasonCode = "TITO_VOID" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await op.PostAsJsonAsync($"/api/v1/slot/tito/{voided}/void-decision", new { approve = true, reasonCode = "TITO_VOID" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await approver.PostAsJsonAsync($"/api/v1/slot/tito/{voided}/void-decision", new { approve = true, reasonCode = "TITO_VOID" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await approver.PostAsJsonAsync($"/api/v1/slot/tito/{voided}/void-decision", new { approve = false, reasonCode = "TITO_VOID" })).StatusCode);

        // Süresi dolacak bileti DB'de geriye çek (basım zamanı 5 gün önce; kısıt: expires_at > issued_at)
        await using (var db = new NpgsqlConnection(api.ConnectionString))
        {
            await db.OpenAsync();
            await using var cmd = new NpgsqlCommand($"ALTER TABLE slot.tito_tickets DISABLE TRIGGER tito_tickets_guard; UPDATE slot.tito_tickets SET issued_at = now() - interval '5 days', expires_at = now() - interval '1 hour' WHERE id = '{expiring}'; ALTER TABLE slot.tito_tickets ENABLE TRIGGER tito_tickets_guard;", db);
            await cmd.ExecuteNonQueryAsync();
        }

        var runs = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => op.PostAsJsonAsync("/api/v1/slot/tito/expire", new { reasonCode = "TITO_EXPIRE" })));
        Assert.All(runs, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        var after = await op.PostAsJsonAsync("/api/v1/slot/tito/expire", new { reasonCode = "TITO_EXPIRE" });
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Contains("\"expired\":0", await after.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains(await op.GetFromJsonAsync<List<TitoItem>>("/api/v1/slot/tito?status=Expired") ?? [], t => t.TicketId == expiring);

        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-30).ToString("O"));
        var to = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"));
        var recon = await op.GetFromJsonAsync<List<Recon>>($"/api/v1/slot/tito/reconciliation?from={from}&to={to}");
        Assert.All(recon!, l => Assert.True(l.Balanced));
        Assert.Equal(HttpStatusCode.BadRequest, (await op.GetAsync($"/api/v1/slot/tito/reconciliation?from={to}&to={from}")).StatusCode);
    }

    [Fact]
    public async Task Ticket_above_the_threshold_is_not_payable_until_a_second_person_approves_and_the_issuer_cannot_redeem()
    {
        await Machine();
        var issuer = await UserWith("slot.tito:issue_manual", "slot.tito:view", "cage.tito:redeem");
        var cashier = await UserWith("cage.tito:redeem", "cage.tito:view");
        var approver = await UserWith("cage.tito:approve");
        var id = Guid.NewGuid();
        var number = Number();
        Assert.Equal(HttpStatusCode.Created, (await issuer.PostAsJsonAsync("/api/v1/slot/tito", IssueBody(id, number, 9_000m))).StatusCode);
        var redeem = new { validationNumber = number, reasonCode = "TITO_CAGE" };

        Assert.Equal(HttpStatusCode.Forbidden, (await issuer.PostAsJsonAsync("/api/v1/slot/tito/redeem", redeem)).StatusCode); // basan bozduramaz
        var first = await (await cashier.PostAsJsonAsync("/api/v1/slot/tito/redeem", redeem)).Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>();
        Assert.True((bool)first!["needsApproval"]!);

        await using var db = new NpgsqlConnection(api.ConnectionString);
        await db.OpenAsync();
        await AssertRejected(db, $"UPDATE slot.tito_tickets SET status = 'RedeemPending' WHERE id = '{id}'"); // DB: onaysız ödemeye açılamaz
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/v1/slot/tito/{id}/redeem-decision", new { approve = true, reasonCode = "X" })).StatusCode); // izin yok
        Assert.Equal(HttpStatusCode.Forbidden, (await issuer.PostAsJsonAsync($"/api/v1/slot/tito/{id}/redeem-decision", new { approve = true, reasonCode = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await approver.PostAsJsonAsync($"/api/v1/slot/tito/{id}/redeem-decision", new { approve = true, reasonCode = "TITO_OK" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await approver.PostAsJsonAsync($"/api/v1/slot/tito/{id}/redeem-decision", new { approve = true, reasonCode = "TITO_OK" })).StatusCode);
        Assert.Contains(await issuer.GetFromJsonAsync<List<TitoItem>>("/api/v1/slot/tito?status=RedeemPending") ?? [], t => t.TicketId == id);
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
