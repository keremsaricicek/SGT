using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Finance.Application.Crypto;
using Sgt.Modules.Finance.Application.Markers;
using Sgt.Modules.Finance.Application.PlayerAccounts;

namespace Sgt.Api.Tests;

/// <summary>Spec 018 (marker ve kripto) uçtan uca, eşzamanlılık ve veritabanı güvenceleri.</summary>
public sealed class MarkerCryptoApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static int _terminal;

    private static string Due(int days = 14) => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(days)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Marker_flow_four_eyes_partial_repayments_and_restricted_player_can_still_repay()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");

        var key = Guid.NewGuid();
        var body = new { requestId = key, playerId = player, shiftId, currency = "TRY", amount = 10_000m, dueDate = Due(), note = "Marker", reasonCode = "MARKER" };
        var requested = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", body);
        var markerId = (await requested.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var repeat = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", body);
        var mismatch = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = key, playerId = player, shiftId, currency = "TRY", amount = 9_000m, dueDate = Due(), note = "Marker", reasonCode = "MARKER" });
        var pastDue = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId, currency = "TRY", amount = 1m, dueDate = Due(-1), note = "Marker", reasonCode = "MARKER" });
        var noNote = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId, currency = "TRY", amount = 1m, dueDate = Due(), note = " ", reasonCode = "MARKER" });
        var noChips = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId, currency = "TRY", amount = 100_001m, dueDate = Due(), note = "Marker", reasonCode = "MARKER" });
        var notYet = await Repay(staff.Cashier, markerId, shiftId, "Cash", 1m);
        var self = await staff.Cashier.PostAsJsonAsync($"/api/v1/markers/{markerId}/decision", new { approve = true, reasonCode = "MARKER" });
        var approved = await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{markerId}/decision", new { approve = true, reasonCode = "MARKER" });
        var twice = await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{markerId}/decision", new { approve = true, reasonCode = "MARKER" });

        Assert.Equal(HttpStatusCode.Created, requested.StatusCode);
        Assert.Equal(markerId, (await repeat.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, pastDue.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, noChips.StatusCode); // tavan altı ama çekmecede yeterli chip yok
        Assert.Equal(HttpStatusCode.Conflict, notYet.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Contains((await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}"))!.Balances, b => b.Instrument == "Chips" && b.Amount == 10_000m);

        var ban = await staff.Manager.PostAsJsonAsync($"/api/v1/players/{player}/restrictions", new { type = "Banned", note = "kısıt", reasonCode = "SECURITY" });
        var blocked = await staff.Cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId, currency = "TRY", amount = 1m, dueDate = Due(), note = "Marker", reasonCode = "MARKER" });
        var repayId = Guid.NewGuid();
        var cash = await Repay(staff.Cashier, markerId, shiftId, "Cash", 4_000m, repayId);
        var cashAgain = await Repay(staff.Cashier, markerId, shiftId, "Cash", 4_000m, repayId);
        var chips = await Repay(staff.Cashier, markerId, shiftId, "Chips", 3_000m);
        var tooMuch = await Repay(staff.Cashier, markerId, shiftId, "Cash", 3_000.01m);
        var plaque = await Repay(staff.Cashier, markerId, shiftId, "Plaque", 1m);
        var open = await staff.Cashier.GetFromJsonAsync<MarkerPage>($"/api/v1/markers?playerId={player}&status=Open");
        var last = await Repay(staff.Cashier, markerId, shiftId, "Cash", 3_000m);
        var settled = await staff.Cashier.GetFromJsonAsync<MarkerPage>($"/api/v1/markers?playerId={player}&status=Settled");
        var closed = await Repay(staff.Cashier, markerId, shiftId, "Cash", 1m);

        Assert.Equal(HttpStatusCode.Created, ban.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode); // yeni değer yok
        Assert.Equal(HttpStatusCode.OK, cash.StatusCode); // istisna: geri ödeme serbest
        Assert.Equal((await cash.Content.ReadFromJsonAsync<MarkerRepaymentResult>())!.TransactionId, (await cashAgain.Content.ReadFromJsonAsync<MarkerRepaymentResult>())!.TransactionId);
        Assert.Equal(HttpStatusCode.OK, chips.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, plaque.StatusCode);
        Assert.Equal(3_000m, Assert.Single(open!.Items).Outstanding);
        Assert.Equal(HttpStatusCode.OK, last.StatusCode);
        Assert.Equal("Settled", Assert.Single(settled!.Items).Status);
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.Cashier.GetAsync("/api/v1/markers?status=Nope")).StatusCode);

        // Çekmece: nakit 100.000 + 4.000 + 3.000; chip 100.000 − 10.000 + 3.000; mutabakat dengeli.
        var summary = await staff.Cashier.GetFromJsonAsync<Sgt.Modules.Finance.Application.Cage.ShiftSummary>($"/api/v1/cage/shifts/{shiftId}");
        Assert.Contains(summary!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Expected == 107_000m);
        Assert.Contains(summary.Balances, b => b.Instrument == "Chips" && b.Currency == "TRY" && b.Expected == 93_000m);
        var reconciliation = await staff.Cashier.GetFromJsonAsync<Sgt.Modules.Finance.Application.Ports.AccountReconciliation>("/api/v1/player-accounts/reconciliation");
        Assert.True(reconciliation!.Balanced);
    }

    [Fact]
    public async Task Marker_reject_and_approval_with_closed_drawer_stock_write_nothing()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "GBP");
        var rejected = await RequestMarker(staff.Cashier, player, shiftId, "GBP", 500m);
        var reject = await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{rejected}/decision", new { approve = false, reasonCode = "MARKER" });
        var afterReject = await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{rejected}/decision", new { approve = true, reasonCode = "MARKER" });
        var unknown = await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{Guid.NewGuid()}/decision", new { approve = true, reasonCode = "MARKER" });

        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, afterReject.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty((await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}"))!.Balances);
        Assert.Equal("Rejected", Assert.Single((await staff.Cashier.GetFromJsonAsync<MarkerPage>($"/api/v1/markers?playerId={player}&status=Rejected"))!.Items).Status);
    }

    [Fact]
    public async Task Parallel_repayments_cannot_exceed_the_outstanding_debt_and_parallel_approvals_issue_once()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "USD");
        var markerId = await RequestMarker(staff.Cashier, player, shiftId, "USD", 1_000m);

        var approvals = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            staff.Manager.PostAsJsonAsync($"/api/v1/markers/{markerId}/decision", new { approve = true, reasonCode = "MARKER" })));
        Assert.Equal(1, approvals.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(approvals.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        var repayments = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Repay(staff.Cashier, markerId, shiftId, "Cash", 400m)));
        var page = await staff.Cashier.GetFromJsonAsync<MarkerPage>($"/api/v1/markers?playerId={player}");

        Assert.InRange(repayments.Count(r => r.StatusCode == HttpStatusCode.OK), 1, 2);
        Assert.All(repayments.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        var marker = Assert.Single(page!.Items);
        Assert.Equal(1_000m - (400m * repayments.Count(r => r.StatusCode == HttpStatusCode.OK)), marker.Outstanding);
        Assert.InRange(marker.Outstanding, 200m, 600m);
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.player_account_transactions WHERE kind = 'MarkerIssue' AND player_id = '{player}'"));
    }

    [Fact]
    public async Task Crypto_flow_duplicate_reference_four_eyes_approval_and_restricted_player()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var other = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");
        var reference = $"TX-{Guid.NewGuid():N}";

        var key = Guid.NewGuid();
        var requested = await Crypto(staff.Cashier, player, shiftId, reference, requestId: key);
        var purchaseId = (await requested.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var repeat = await Crypto(staff.Cashier, player, shiftId, reference, requestId: key);
        var mismatch = await Crypto(staff.Cashier, player, shiftId, reference, requestId: key, cryptoAmount: 0.02m);
        var duplicate = await Crypto(staff.Cashier, other, shiftId, reference);
        var otherNetwork = await Crypto(staff.Cashier, other, shiftId, reference, network: "ETH");
        var badNetwork = await Crypto(staff.Cashier, other, shiftId, "TX-X", network: "DOGE");
        var noReference = await Crypto(staff.Cashier, other, shiftId, " ");
        var self = await staff.Cashier.PostAsJsonAsync($"/api/v1/crypto-purchases/{purchaseId}/decision", new { approve = true, reasonCode = "CRYPTO" });
        var approved = await staff.Manager.PostAsJsonAsync($"/api/v1/crypto-purchases/{purchaseId}/decision", new { approve = true, reasonCode = "CRYPTO" });
        var twice = await staff.Manager.PostAsJsonAsync($"/api/v1/crypto-purchases/{purchaseId}/decision", new { approve = true, reasonCode = "CRYPTO" });
        var list = await staff.Cashier.GetFromJsonAsync<CryptoPurchasePage>($"/api/v1/crypto-purchases?playerId={player}&status=Approved");

        Assert.Equal(HttpStatusCode.Created, requested.StatusCode);
        Assert.Equal(purchaseId, (await repeat.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Created, otherNetwork.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badNetwork.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noReference.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        var item = Assert.Single(list!.Items);
        Assert.Equal(30_000m, item.Amount);
        Assert.Equal(30_000m, item.ApprovedTryEquivalent);
        Assert.Contains((await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}"))!.Balances, b => b.Instrument == "Chips" && b.Amount == 30_000m);

        // Kısıtlı oyuncu: istek açılamaz; bekleyen kayıt onaylanamaz ama reddedilebilir.
        var pending = (await (await Crypto(staff.Cashier, other, shiftId, $"TX-{Guid.NewGuid():N}")).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await staff.Manager.PostAsJsonAsync($"/api/v1/players/{other}/restrictions", new { type = "Banned", note = "kısıt", reasonCode = "SECURITY" });
        var blocked = await Crypto(staff.Cashier, other, shiftId, $"TX-{Guid.NewGuid():N}");
        var approveBlocked = await staff.Manager.PostAsJsonAsync($"/api/v1/crypto-purchases/{pending}/decision", new { approve = true, reasonCode = "CRYPTO" });
        var rejectFree = await staff.Manager.PostAsJsonAsync($"/api/v1/crypto-purchases/{pending}/decision", new { approve = false, reasonCode = "CRYPTO" });

        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, approveBlocked.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, rejectFree.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.Cashier.GetAsync("/api/v1/crypto-purchases?status=Nope")).StatusCode);

        // Kripto alımı net kayıp tabanında buy-in sayılır: 30.000 giriş, oyuncu hepsini kaybederse discount istenebilir.
        await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "BJ-9", currency = "TRY", delta = -30_000m, reasonCode = "HAND" });
        var discount = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "TRY", amount = 9_000m, note = "Kayıp iadesi", reasonCode = "DISCOUNT" });
        var tooMuch = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "TRY", amount = 9_000.01m, note = "Kayıp iadesi", reasonCode = "DISCOUNT" });
        Assert.Equal(HttpStatusCode.Created, discount.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
    }

    [Fact]
    public async Task Parallel_requests_with_the_same_network_and_reference_create_one_record()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");
        var reference = $"TX-{Guid.NewGuid():N}";

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Crypto(staff.Cashier, player, shiftId, reference)));

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.crypto_purchases WHERE tx_reference = '{reference.ToUpperInvariant()}'"));
    }

    [Fact]
    public async Task Database_guards_marker_and_crypto_headers_repayments_and_totals()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");
        var pending = await RequestMarker(staff.Cashier, player, shiftId, "TRY", 100m);
        var approved = await RequestMarker(staff.Cashier, player, shiftId, "TRY", 200m);
        await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{approved}/decision", new { approve = true, reasonCode = "MARKER" });
        var repayment = Guid.NewGuid();
        await Repay(staff.Cashier, approved, shiftId, "Cash", 50m, repayment);
        var purchase = (await (await Crypto(staff.Cashier, player, shiftId, $"TX-{Guid.NewGuid():N}", currency: "TRY")).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var decidedPurchase = (await (await Crypto(staff.Cashier, player, shiftId, $"TX-{Guid.NewGuid():N}", currency: "TRY")).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await staff.Manager.PostAsJsonAsync($"/api/v1/crypto-purchases/{decidedPurchase}/decision", new { approve = true, reasonCode = "CRYPTO" });
        await using var connection = await Open();

        await AssertRejected(connection, $"UPDATE finance.markers SET amount = 1 WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE finance.markers SET due_date = due_date + 1 WHERE id = '{approved}'");
        await AssertRejected(connection, $"UPDATE finance.markers SET status = 'Pending' WHERE id = '{approved}'");
        await AssertRejected(connection, $"UPDATE finance.markers SET repaid_amount = 10, repayments_count = 1 WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE finance.markers SET repaid_amount = repaid_amount - 10 WHERE id = '{approved}'");
        await AssertRejected(connection, $"UPDATE finance.markers SET repaid_amount = 1000, repayments_count = repayments_count + 1 WHERE id = '{approved}'");
        await AssertRejected(connection, $"DELETE FROM finance.markers WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE finance.marker_repayments SET amount = 1 WHERE id = '{repayment}'");
        await AssertRejected(connection, $"DELETE FROM finance.marker_repayments WHERE id = '{repayment}'");
        await AssertRejected(connection, $"UPDATE finance.markers SET status = 'Approved', decided_by = requested_by, decided_at = now(), issue_transaction_id = gen_random_uuid() WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE finance.crypto_purchases SET amount = 1 WHERE id = '{purchase}'");
        await AssertRejected(connection, $"UPDATE finance.crypto_purchases SET network = 'ETH' WHERE id = '{purchase}'");
        await AssertRejected(connection, $"UPDATE finance.crypto_purchases SET status = 'Pending' WHERE id = '{decidedPurchase}'");
        await AssertRejected(connection, $"UPDATE finance.crypto_purchases SET status = 'Approved', decided_by = requested_by, decided_at = now(), transaction_id = gen_random_uuid(), approved_try_equivalent = 1 WHERE id = '{purchase}'");
        await AssertRejected(connection, $"DELETE FROM finance.crypto_purchases WHERE id = '{purchase}'");

        // Kısmi UNIQUE: referanssız kayıtlar çakışmaz, aynı (ağ, referans) çakışır.
        Assert.Equal(1L, await Scalar(connection, "SELECT count(*) FROM pg_indexes WHERE schemaname = 'finance' AND indexdef LIKE '%UNIQUE%tenant_id, network, tx_reference%WHERE%tx_reference IS NOT NULL%'"));
        // Geri ödeme toplamı satırların toplamıyla tutar; onaylı marker'ın defter işlemi vardır.
        Assert.Equal(0L, await Scalar(connection, """
            SELECT count(*) FROM finance.markers m
            WHERE m.repaid_amount <> COALESCE((SELECT sum(r.amount) FROM finance.marker_repayments r WHERE r.tenant_id = m.tenant_id AND r.marker_id = m.id), 0)
               OR (m.status = 'Approved' AND NOT EXISTS (SELECT 1 FROM finance.player_account_transactions t WHERE t.tenant_id = m.tenant_id AND t.id = m.issue_transaction_id AND t.kind = 'MarkerIssue'))
            """));
    }

    private static async Task<Guid> RequestMarker(HttpClient cashier, Guid player, Guid shiftId, string currency, decimal amount) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId, currency, amount, dueDate = Due(), note = "Marker", reasonCode = "MARKER" }))
            .Content.ReadFromJsonAsync<IdResponse>())!.Id;

    private static async Task<HttpResponseMessage> Repay(HttpClient cashier, Guid markerId, Guid shiftId, string instrument, decimal amount, Guid? repaymentId = null) =>
        await cashier.PostAsJsonAsync($"/api/v1/markers/{markerId}/repayments", new { repaymentId = repaymentId ?? Guid.NewGuid(), shiftId, instrument, amount, reasonCode = "REPAY" });

    private static async Task<HttpResponseMessage> Crypto(
        HttpClient cashier, Guid player, Guid shiftId, string reference, string network = "BTC", string currency = "TRY", decimal cryptoAmount = 0.01m, Guid? requestId = null, decimal? rate = null) =>
        await cashier.PostAsJsonAsync("/api/v1/crypto-purchases", new
        {
            requestId = requestId ?? Guid.NewGuid(), playerId = player, shiftId, target = "Chips", network, txReference = reference, cryptoAmount, rate = rate ?? (network == "ETH" ? 120_000m : 3_000_000m), currency, reasonCode = "CRYPTO",
        });

    private async Task<(HttpClient Cashier, HttpClient Inspector, HttpClient Manager)> Staff()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var cashier = UserId.New();
        var inspector = UserId.New();
        var manager = UserId.New();
        foreach (var user in new[] { cashier, inspector, manager })
        {
            await api.AddUser(user);
        }

        await TestRoles.GrantTo(admin, cashier, "player.profile:create", "cage.shift:open", "cage.shift:close", "cage.summary:view", "marker.issue:request", "marker.repayment:record",
            "marker.follow:view", "crypto.purchase:request", "crypto.purchase:view", "account.player:view", "account.reconciliation:view", "account.discount:request");
        await TestRoles.GrantTo(admin, inspector, "account.hand:record");
        await TestRoles.GrantTo(admin, manager, "marker.issue:approve", "crypto.purchase:approve", "player.restrictions:add");
        return (Terminal(api.ClientFor(cashier)), Terminal(api.ClientFor(inspector)), Terminal(api.ClientFor(manager)));
    }

    private static HttpClient Terminal(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", $"MRK-{Interlocked.Increment(ref _terminal)}");
        return client;
    }

    private static async Task<Guid> RegisterPlayer(HttpClient cashier) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Marker", lastName = "Deneme", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"M{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;

    private static async Task<Guid> OpenShift(HttpClient cashier, string currency)
    {
        var opened = await cashier.PostAsJsonAsync("/api/v1/cage/shifts", new
        {
            opening = new[]
            {
                new { instrument = "Cash", currency, amount = 100_000m },
                new { instrument = "Chips", currency, amount = 100_000m },
                new { instrument = "Plaque", currency, amount = 100_000m },
            },
            reasonCode = "SHIFT_START",
        });
        return (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    private async Task<NpgsqlConnection> Open()
    {
        var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<long> Scalar(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record IdResponse(Guid Id);
}
