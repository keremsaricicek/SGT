using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.StaffPayouts;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Spec 064–067: handpay (dört göz + kasa ödemesi), slot sayımı, NEXIO adaptörü, oyuncu oturumu; DB tetikleyicileri ve kısıtları gerçek PostgreSQL'de.</summary>
public sealed class SlotOpsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    private sealed record PlayerReg(Guid PlayerId);

    private sealed record PayoutPage(List<PayoutItem> Items, string? NextCursor);

    private sealed record PayoutItem(Guid Id, string Kind, Guid SourceId, decimal Amount, string Status);

    private sealed record HandpayItem(Guid HandpayId, string Status, decimal NetAmount, decimal TaxAmount);

    private sealed record DropItem(Guid CountId, decimal Counted, decimal? Variance, bool OverThreshold, bool IsReversed);

    private sealed record AlertItem(string Kind, string Detail);

    private sealed record IngestReportResponse(int Accepted, int Duplicates, int Unmapped, int Invalid);

    private static string Asset() => $"T-{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private async Task<NpgsqlConnection> Db()
    {
        var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        return connection;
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

    [Fact]
    public async Task Handpay_needs_a_second_approver_then_a_cashier_pays_the_net_amount_once_and_slot_sees_it_paid()
    {
        var recorder = await UserWith("slot.jackpot:record", "slot.jackpot:view", "slot.jackpot:approve");
        var approver = await UserWith("slot.jackpot:approve");
        var id = Guid.NewGuid();
        var body = new { handpayId = id, assetNumber = Asset(), kind = "Jackpot", amount = 1_500m, currency = "TRY", taxPercent = 20m, occurredAt = DateTimeOffset.UtcNow.AddMinutes(-2), note = "Jackpot", reasonCode = "HANDPAY" };

        Assert.Equal(HttpStatusCode.Created, (await recorder.PostAsJsonAsync("/api/v1/slot/handpays", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await recorder.PostAsJsonAsync("/api/v1/slot/handpays", body)).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.Conflict, (await recorder.PostAsJsonAsync("/api/v1/slot/handpays", body with { amount = 9m })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await recorder.PostAsJsonAsync($"/api/v1/slot/handpays/{id}/decide", new { approve = true, reasonCode = "HANDPAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await approver.PostAsJsonAsync($"/api/v1/slot/handpays/{id}/decide", new { approve = true, reasonCode = "HANDPAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await approver.PostAsJsonAsync($"/api/v1/slot/handpays/{id}/decide", new { approve = false, reasonCode = "HANDPAY" })).StatusCode);

        var listed = (await recorder.GetFromJsonAsync<List<HandpayItem>>("/api/v1/slot/handpays?status=Approved"))!.Single(h => h.HandpayId == id);
        Assert.Equal((1_200m, 300m), (listed.NetAmount, listed.TaxAmount));

        // Outbox -> Finance (tüketici doğrudan çağrılır: aynı olay iki kez gelse de tek kayıt)
        var approved = new HandpayApprovedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "SLOT", ReasonCode.Of("HANDPAY"), Guid.NewGuid()),
            id, "X", "Jackpot", "TRY", 1_500m, 20m, 300m, 1_200m, null);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventHandler<HandpayApprovedV1>>().OfType<HandpayApprovedConsumer>().Single();
            await consumer.Handle(approved, default);
        }

        var cashier = await UserWith("cage.shift:open", "cage.summary:view", "cage.handpay:view", "cage.handpay:pay", "cage.staff_payouts:view", "cage.staff_payouts:apply");
        var shift = (await (await cashier.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 10_000m } }, reasonCode = "SHIFT_START" }))
            .Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var payout = Assert.Single((await cashier.GetFromJsonAsync<PayoutPage>("/api/v1/handpay-payouts?status=Pending"))!.Items, p => p.SourceId == id);
        Assert.Equal((1_200m, "Handpay"), (payout.Amount, payout.Kind));
        Assert.DoesNotContain((await cashier.GetFromJsonAsync<PayoutPage>("/api/v1/staff-payouts?status=Pending"))!.Items, p => p.SourceId == id);
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.PostAsJsonAsync($"/api/v1/staff-payouts/{payout.Id}/apply", new { method = "Cash", shiftId = shift, reasonCode = "PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsJsonAsync($"/api/v1/handpay-payouts/{payout.Id}/pay", new { shiftId = shift, reasonCode = "PAY" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsJsonAsync($"/api/v1/handpay-payouts/{payout.Id}/pay", new { shiftId = shift, reasonCode = "PAY" })).StatusCode);

        await using var db = await Db();
        Assert.Equal(1L, await Count(db, $"SELECT count(*) FROM finance.cage_transactions WHERE id = '{payout.Id}' AND type = 'StaffPayout' AND amount = 1200 AND shift_id = '{shift}'"));

        // Finance -> Slot: ödendi olayı
        var paid = new StaffPayoutChangedV1(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "KASA", ReasonCode.Of("PAY"), Guid.NewGuid()),
            payout.Id, "Handpay", id, "Applied", "TRY", 1_200m, "Cash", shift, null);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventHandler<StaffPayoutChangedV1>>().Single(h => h.GetType().Name == "HandpayPaidConsumer");
            await consumer.Handle(paid, default);
            await consumer.Handle(paid, default);
        }

        Assert.Contains((await recorder.GetFromJsonAsync<List<HandpayItem>>("/api/v1/slot/handpays?status=Paid"))!, h => h.HandpayId == id);

        // Veritabanı koruması: silinemez, asıl alan değişmez, karar geri alınamaz
        await AssertRejected(db, $"DELETE FROM slot.handpays WHERE id = '{id}'");
        await AssertRejected(db, $"UPDATE slot.handpays SET gross_amount = 1, tax_amount = 0 WHERE id = '{id}'");
        await AssertRejected(db, $"UPDATE slot.handpays SET status = 'Pending', decided_by = NULL, decided_at = NULL, decided_terminal = NULL, decided_reason_code = NULL, decided_correlation_id = NULL, paid_at = NULL WHERE id = '{id}'");
        await AssertRejected(db, $"UPDATE slot.handpays SET decided_by = requested_by WHERE id = '{id}'");
    }

    [Fact]
    public async Task Drop_count_compares_to_the_meter_raises_an_alert_and_is_corrected_only_by_a_single_four_eyes_reversal()
    {
        var counter = await UserWith(
            "slot.inventory:define", "slot.meters:enter", "slot.drop_count:count", "slot.drop_count:view", "slot.drop_count:request_reversal", "slot.alerts:view", "slot.inventory:view");
        var approver = await UserWith("slot.drop_count:approve_reversal");
        var asset = Asset();
        var created = await counter.PostAsJsonAsync("/api/v1/slot/machines", new { assetNumber = asset, location = "S", brand = "D", model = "M", denomination = 0.05m, currency = "TRY", theoreticalHoldPercent = 10m, reasonCode = "SETUP" });
        var machineId = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var t = DateTimeOffset.UtcNow.AddHours(-3);
        async Task Reading(int n, decimal drop) => Assert.Equal(HttpStatusCode.NoContent, (await counter.PostAsJsonAsync("/api/v1/slot/readings", new
        {
            assetNumber = asset, readAt = t.AddHours(n), coinIn = drop * 10, coinOut = 0m, jackpot = 0m, gamesPlayed = 1L, drop, reference = $"{asset}-{n}", reasonCode = "METERS",
        })).StatusCode);
        async Task<Guid> CountDrop(decimal counted)
        {
            var id = Guid.NewGuid();
            var r = await counter.PostAsJsonAsync("/api/v1/slot/drop-counts", new { countId = id, assetNumber = asset, counted, reasonCode = "DROP_COUNT" });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return id;
        }

        await Reading(0, 1_000m);
        var first = await CountDrop(1_000m);
        await Reading(1, 1_500m);
        var second = await CountDrop(450m); // sayaç farkı 500, sayılan 450: fark -50, eşik 5 -> uyarı

        var list = (await counter.GetFromJsonAsync<List<DropItem>>($"/api/v1/slot/drop-counts?machineId={machineId}"))!;
        Assert.Null(list.Single(c => c.CountId == first).Variance);
        var row = list.Single(c => c.CountId == second);
        Assert.Equal((-50m, true), (row.Variance, row.OverThreshold));
        Assert.Contains((await counter.GetFromJsonAsync<List<AlertItem>>("/api/v1/slot/alerts?openOnly=true"))!, a => a.Kind == "DropVariance" && a.Detail.Contains(asset));
        Assert.Equal(HttpStatusCode.Created, (await counter.PostAsJsonAsync("/api/v1/slot/drop-counts", new { countId = second, assetNumber = asset, counted = 450m, reasonCode = "DROP_COUNT" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await counter.PostAsJsonAsync("/api/v1/slot/drop-counts", new { countId = second, assetNumber = asset, counted = 1m, reasonCode = "DROP_COUNT" })).StatusCode);

        var reversalId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await counter.PostAsJsonAsync($"/api/v1/slot/drop-counts/{second}/reversals", new { reversalId, note = "yanlış sayıldı", reasonCode = "FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await counter.PostAsJsonAsync($"/api/v1/slot/drop-counts/{second}/reversals", new { reversalId = Guid.NewGuid(), note = "tekrar", reasonCode = "FIX" })).StatusCode);
        var self = await UserWith("slot.drop_count:approve_reversal", "slot.drop_count:request_reversal");
        var own = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await self.PostAsJsonAsync($"/api/v1/slot/drop-counts/{first}/reversals", new { reversalId = own, note = "x", reasonCode = "FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await self.PostAsJsonAsync($"/api/v1/slot/drop-count-reversals/{own}/decide", new { approve = true, reasonCode = "FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await approver.PostAsJsonAsync($"/api/v1/slot/drop-count-reversals/{reversalId}/decide", new { approve = true, reasonCode = "FIX" })).StatusCode);
        Assert.True((await counter.GetFromJsonAsync<List<DropItem>>($"/api/v1/slot/drop-counts?machineId={machineId}"))!.Single(c => c.CountId == second).IsReversed);

        await using var db = await Db();
        await AssertRejected(db, $"UPDATE slot.drop_counts SET counted = 1 WHERE id = '{second}'");
        await AssertRejected(db, $"DELETE FROM slot.drop_counts WHERE id = '{second}'");
        await AssertRejected(db, $"DELETE FROM slot.drop_count_reversals WHERE id = '{reversalId}'");
        await AssertRejected(db, $"UPDATE slot.drop_count_reversals SET status = 'Rejected' WHERE id = '{reversalId}'");
        await AssertRejected(db, $"INSERT INTO slot.drop_count_reversals (tenant_id, id, count_id, note, status, requested_by, requested_terminal, requested_reason_code, requested_correlation_id, requested_at) SELECT tenant_id, gen_random_uuid(), count_id, 'x', 'Pending', requested_by, 'T', 'R', gen_random_uuid(), now() FROM slot.drop_count_reversals WHERE id = '{reversalId}'");
        Assert.Equal(1L, await Count(db, $"SELECT count(*) FROM slot.outbox_messages WHERE type LIKE '%SlotDropCountedV1%' AND payload::text LIKE '%{second}%' AND payload::text LIKE '%-450%'"));
    }

    [Fact]
    public async Task Nexio_feed_is_mapped_audited_published_as_the_single_contract_and_never_twice()
    {
        var op = await UserWith("slot.integration:map", "slot.integration:ingest", "slot.integration:view");
        var vendor = $"NX-{Guid.NewGuid():N}"[..10];
        var asset = Asset();
        var at = DateTimeOffset.UtcNow.AddHours(-1).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        string Row(string machine) => "{\"machine\":\"" + machine + "\",\"seq\":\"1\",\"at\":\"" + at + "\",\"meters\":{\"TOTAL_IN\":100.5,\"TOTAL_OUT\":50,\"JACKPOT\":0,\"GAMES\":10}}";
        var feed = "{\"readings\":[" + Row(vendor) + "," + Row(vendor + "-X") + "]}";


        Assert.Equal(HttpStatusCode.BadRequest, (await op.PostAsJsonAsync("/api/v1/slot/integration/vendor-mappings", new { source = "Nexio", vendorMachineId = vendor, assetNumber = "!!", reasonCode = "MAP" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync("/api/v1/slot/integration/vendor-mappings", new { source = "Nexio", vendorMachineId = vendor, assetNumber = asset, reasonCode = "MAP" })).StatusCode);
        Assert.Contains((await op.GetFromJsonAsync<List<System.Text.Json.Nodes.JsonObject>>("/api/v1/slot/integration/vendor-mappings?source=Nexio"))!, m => m["vendorMachineId"]!.GetValue<string>() == vendor);

        var first = (await (await op.PostAsJsonAsync("/api/v1/slot/integration/ingest", new { source = "Nexio", content = feed, reasonCode = "INGEST" })).Content.ReadFromJsonAsync<IngestReportResponse>())!;
        var again = (await (await op.PostAsJsonAsync("/api/v1/slot/integration/ingest", new { source = "Nexio", content = feed, reasonCode = "INGEST" })).Content.ReadFromJsonAsync<IngestReportResponse>())!;
        Assert.Equal(new IngestReportResponse(1, 0, 1, 0), first);
        Assert.Equal(new IngestReportResponse(0, 1, 1, 0), again);
        Assert.Equal(HttpStatusCode.BadRequest, (await op.PostAsJsonAsync("/api/v1/slot/integration/ingest", new { source = "Bilinmeyen", content = feed, reasonCode = "INGEST" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await op.PostAsJsonAsync("/api/v1/slot/integration/ingest", new { source = "Nexio", content = "{bozuk", reasonCode = "INGEST" })).StatusCode);

        await using var db = await Db();
        Assert.Equal(1L, await Count(db, $"SELECT count(*) FROM slot.outbox_messages WHERE type LIKE '%SlotMetersReportedV1%' AND payload::text LIKE '%Nexio:{vendor}:1%' AND payload::text LIKE '%{asset}%'"));
        Assert.Equal(1L, await Count(db, $"SELECT count(*) FROM slot.source_ingests WHERE reference = 'Nexio:{vendor}:1'"));
        await AssertRejected(db, $"DELETE FROM slot.source_ingests WHERE reference = 'Nexio:{vendor}:1'");
    }

    [Fact]
    public async Task Card_session_records_the_meter_delta_once_and_the_database_keeps_one_open_session_per_machine_and_player()
    {
        var op = await UserWith(
            "player.profile:create", "slot.inventory:define", "slot.meters:enter", "slot.sessions:card_in", "slot.sessions:card_out", "slot.sessions:view");
        var player = (await (await op.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Slot", lastName = "Oyuncu", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId", documentNumber = $"S{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerReg>())!;
        var asset = Asset();
        var other = Asset();
        foreach (var a in new[] { asset, other })
        {
            await op.PostAsJsonAsync("/api/v1/slot/machines", new { assetNumber = a, location = "S", brand = "D", model = "M", denomination = 0.05m, currency = "TRY", theoreticalHoldPercent = 10m, reasonCode = "SETUP" });
            await op.PostAsJsonAsync("/api/v1/slot/readings", new { assetNumber = a, readAt = DateTimeOffset.UtcNow.AddHours(-3), coinIn = 100m, coinOut = 50m, jackpot = 0m, gamesPlayed = 5L, reference = $"{a}-0", reasonCode = "METERS" });
        }

        var sessionId = Guid.NewGuid();
        var cardIn = new { sessionId, assetNumber = asset, playerId = player.PlayerId, reasonCode = "CARD_IN" };
        Assert.Equal(HttpStatusCode.Created, (await op.PostAsJsonAsync("/api/v1/slot/sessions/card-in", cardIn)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await op.PostAsJsonAsync("/api/v1/slot/sessions/card-in", cardIn)).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync("/api/v1/slot/sessions/card-in", new { sessionId = Guid.NewGuid(), assetNumber = other, playerId = player.PlayerId, reasonCode = "CARD_IN" })).StatusCode);

        await op.PostAsJsonAsync("/api/v1/slot/readings", new { assetNumber = asset, readAt = DateTimeOffset.UtcNow.AddHours(-1), coinIn = 600m, coinOut = 400m, jackpot = 0m, gamesPlayed = 105L, reference = $"{asset}-1", reasonCode = "METERS" });
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync($"/api/v1/slot/sessions/{sessionId}/card-out", new { reasonCode = "CARD_OUT" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await op.PostAsJsonAsync($"/api/v1/slot/sessions/{sessionId}/card-out", new { reasonCode = "CARD_OUT" })).StatusCode);

        var sessions = (await op.GetFromJsonAsync<List<System.Text.Json.Nodes.JsonObject>>($"/api/v1/slot/sessions?playerId={player.PlayerId}"))!;
        var s = Assert.Single(sessions);
        Assert.Equal((500m, 350m, 50m), (s["coinIn"]!.GetValue<decimal>(), s["coinOut"]!.GetValue<decimal>(), s["theoreticalWin"]!.GetValue<decimal>()));

        await using var db = await Db();
        Assert.Equal(1L, await Count(db, $"SELECT count(*) FROM slot.outbox_messages WHERE type LIKE '%SlotSessionEndedV1%' AND payload::text LIKE '%{sessionId}%'"));
        await AssertRejected(db, $"UPDATE slot.slot_sessions SET start_coin_in = 0 WHERE id = '{sessionId}'");
        await AssertRejected(db, $"UPDATE slot.slot_sessions SET end_coin_in = 9999, end_coin_out = 9999, end_jackpot = 9999 WHERE id = '{sessionId}'");
        await AssertRejected(db, $"DELETE FROM slot.slot_sessions WHERE id = '{sessionId}'");
    }
}
