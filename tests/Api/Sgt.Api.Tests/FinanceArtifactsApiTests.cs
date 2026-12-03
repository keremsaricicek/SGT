using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Finance.Application.CashComps;

namespace Sgt.Api.Tests;

/// <summary>Spec 019 (finans artıkları) uçtan uca: nakit comp ödemesi, günlük özet, ana kasa tutarlılığı, tesis ayarı.</summary>
public sealed class FinanceArtifactsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static int _terminal;

    [Fact]
    public async Task Cash_comp_payment_pays_below_threshold_directly_above_threshold_with_second_person_and_is_idempotent()
    {
        var (cashier, manager) = await Staff();
        var player = await RegisterPlayer(cashier);
        var shiftId = await OpenShift(cashier);
        var small = await Seed(player, 5_000m);
        var big = await Seed(player, 40_000m);
        var race = await Seed(player, 1_000m);

        var paid = await Pay(cashier, small, shiftId);
        var again = await Pay(cashier, small, shiftId);
        var requested = await Pay(cashier, big, shiftId);
        var self = await cashier.PostAsJsonAsync($"/api/v1/cash-comps/{big}/decision", new { approve = true, reasonCode = "COMP" });
        var approved = await manager.PostAsJsonAsync($"/api/v1/cash-comps/{big}/decision", new { approve = true, reasonCode = "COMP" });
        var twice = await manager.PostAsJsonAsync($"/api/v1/cash-comps/{big}/decision", new { approve = true, reasonCode = "COMP" });
        var bigAgain = await Pay(cashier, big, shiftId);
        var byManager = await Pay(manager, race, shiftId); // vardiya sahibi değil (ve izni yok)
        var parallel = await Task.WhenAll(Pay(cashier, race, shiftId), Pay(cashier, race, shiftId));

        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var paidBody = (await paid.Content.ReadFromJsonAsync<CashCompPayoutResult>())!;
        Assert.Equal("Paid", paidBody.Status);
        Assert.Equal(paidBody.TransactionId, (await again.Content.ReadFromJsonAsync<CashCompPayoutResult>())!.TransactionId);
        Assert.Equal("AwaitingApproval", (await requested.Content.ReadFromJsonAsync<CashCompPayoutResult>())!.Status);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, twice.StatusCode); // aynı onayın tekrarı idempotent; ikinci ödeme yok (aşağıda sayılır)
        Assert.Equal("Paid", (await bigAgain.Content.ReadFromJsonAsync<CashCompPayoutResult>())!.Status);
        Assert.Equal(HttpStatusCode.Forbidden, byManager.StatusCode);
        Assert.Contains(parallel, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(parallel, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));

        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE type = 'CashCompPayout' AND id = (SELECT paid_transaction_id FROM finance.cash_comp_payouts WHERE comp_id = '{race}')"));
        Assert.Equal(3L, await Scalar(connection, $"SELECT count(*) FROM finance.cage_transactions WHERE type = 'CashCompPayout' AND shift_id = '{shiftId}'"));
        Assert.Equal(0L, await Scalar(connection, $"SELECT count(*) FROM (SELECT transaction_id FROM finance.ledger_entries GROUP BY transaction_id, currency HAVING sum(amount) <> 0) x"));

        // Çekmece: 100.000 − 5.000 − 40.000 − 1.000
        var summary = await cashier.GetFromJsonAsync<Sgt.Modules.Finance.Application.Cage.ShiftSummary>($"/api/v1/cage/shifts/{shiftId}");
        Assert.Contains(summary!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Expected == 54_000m);
        var page = await cashier.GetFromJsonAsync<CashCompPayoutPage>("/api/v1/cash-comps?status=Paid&limit=2");
        Assert.Equal(2, page!.Items.Count);
        Assert.NotNull(page.NextCursor);
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.GetAsync("/api/v1/cash-comps?status=Nope")).StatusCode);

        // Ödenmiş kayıt değişmez; sahte ödendi kaydı (defter işlemi yok) reddedilir; silinemez.
        var pending = await Seed(player, 100m);
        await AssertRejected(connection, $"UPDATE finance.cash_comp_payouts SET amount = 1 WHERE comp_id = '{pending}'");
        await AssertRejected(connection, $"UPDATE finance.cash_comp_payouts SET status = 'Pending' WHERE comp_id = '{small}'");
        await AssertRejected(connection, $"DELETE FROM finance.cash_comp_payouts WHERE comp_id = '{pending}'");
        await AssertRejected(connection, $"UPDATE finance.cash_comp_payouts SET status = 'Paid', shift_id = '{shiftId}', requested_by = actor_id, paid_by = actor_id, paid_at = now(), paid_transaction_id = gen_random_uuid() WHERE comp_id = '{pending}'");
    }

    [Fact]
    public async Task Daily_cage_summary_includes_account_marker_and_cash_comp_flows()
    {
        var (cashier, manager) = await Staff();
        var player = await RegisterPlayer(cashier);
        var shiftId = await OpenShift(cashier);
        var before = await TodayFlows();

        await cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "TRY", amount = 20_000m, reasonCode = "BUYIN" });
        await cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/cash-outs", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "TRY", amount = 5_000m, reasonCode = "CASHOUT" });
        var marker = (await (await cashier.PostAsJsonAsync("/api/v1/markers", new
        {
            requestId = Guid.NewGuid(), playerId = player, shiftId, currency = "TRY", amount = 3_000m, dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), note = "Marker", reasonCode = "MARKER",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await manager.PostAsJsonAsync($"/api/v1/markers/{marker}/decision", new { approve = true, reasonCode = "MARKER" });
        await cashier.PostAsJsonAsync($"/api/v1/markers/{marker}/repayments", new { repaymentId = Guid.NewGuid(), shiftId, instrument = "Cash", amount = 1_000m, reasonCode = "REPAY" });
        var comp = await Seed(player, 2_000m);
        await Pay(cashier, comp, shiftId);
        var after = await TodayFlows();

        Assert.Equal(20_000m, after.AccountBuyIns - before.AccountBuyIns);
        Assert.Equal(5_000m, after.AccountCashOuts - before.AccountCashOuts);
        Assert.Equal(3_000m, after.MarkersIssued - before.MarkersIssued);
        Assert.Equal(1_000m, after.MarkerRepayments - before.MarkerRepayments);
        Assert.Equal(2_000m, after.CashCompPayouts - before.CashCompPayouts);
    }

    [Fact]
    public async Task Daily_flows_follow_the_approval_day_not_the_request_day()
    {
        var (cashier, manager) = await Staff();
        var player = await RegisterPlayer(cashier);
        var shiftId = await OpenShift(cashier);
        var beforeToday = await Flows(0);
        var beforeYesterday = await Flows(-1);
        var marker = (await (await cashier.PostAsJsonAsync("/api/v1/markers", new
        {
            requestId = Guid.NewGuid(), playerId = player, shiftId, currency = "TRY", amount = 7_000m, dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), note = "Marker", reasonCode = "MARKER",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await using (var connection = await Open())
        {
            // Dün gece istek, bugün onay: isteği dünkü güne al (Pending iken; test düzeneği).
            await new NpgsqlCommand($"UPDATE finance.player_account_transactions SET requested_at = requested_at - interval '1 day' WHERE id = '{marker}'", connection).ExecuteNonQueryAsync();
        }

        await manager.PostAsJsonAsync($"/api/v1/markers/{marker}/decision", new { approve = true, reasonCode = "MARKER" });

        Assert.Equal(7_000m, (await Flows(0)).MarkersIssued - beforeToday.MarkersIssued);
        Assert.Equal(0m, (await Flows(-1)).MarkersIssued - beforeYesterday.MarkersIssued);
    }

    private async Task<Sgt.Modules.Finance.Contracts.CageFlowTotals> Flows(int dayOffset)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var summary = await scope.ServiceProvider.GetRequiredService<Sgt.Modules.Finance.Contracts.IDailyCageQuery>().For(ApiFactory.Tenant, BusinessDay.For(clock.LocalToday().AddDays(dayOffset)), default);
        return summary.Flows?.SingleOrDefault(f => f.Currency == "TRY") ?? new Sgt.Modules.Finance.Contracts.CageFlowTotals("TRY", 0, 0, 0, 0, 0, 0, 0);
    }

    [Fact]
    public async Task Vault_consistency_detects_a_balance_that_differs_from_the_ledger()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var maker = UserId.New();
        var checker = UserId.New();
        await api.AddUser(maker);
        await api.AddUser(checker);
        await TestRoles.GrantTo(admin, maker, "vault.external:request", "vault.stock:view");
        await TestRoles.GrantTo(admin, checker, "vault.external:approve");
        var makerClient = Terminal(api.ClientFor(maker));
        var checkerClient = Terminal(api.ClientFor(checker));

        var created = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new
        {
            requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Plaque", currency = "GBP", amount = 700m } }, note = "Tedarik", reasonCode = "VAULT",
        });
        var id = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await checkerClient.PostAsJsonAsync($"/api/v1/vault/external/{id}/decision", new { approve = true, reasonCode = "VAULT" });

        var ok = await makerClient.GetFromJsonAsync<Sgt.Modules.Finance.Application.Treasury.VaultConsistency>("/api/v1/vault/consistency");
        Assert.True(ok!.Consistent);
        Assert.Contains(ok.Lines, l => l is { Instrument: "Plaque", Currency: "GBP", Balance: 700m, LedgerTotal: 700m });

        await using var connection = await Open();
        await new NpgsqlCommand($"UPDATE finance.vault_balances SET amount = amount + 5 WHERE tenant_id = '{ApiFactory.Tenant.Value}' AND instrument = 'Plaque' AND currency = 'GBP'", connection).ExecuteNonQueryAsync();
        var broken = await makerClient.GetFromJsonAsync<Sgt.Modules.Finance.Application.Treasury.VaultConsistency>("/api/v1/vault/consistency");
        await new NpgsqlCommand($"UPDATE finance.vault_balances SET amount = amount - 5 WHERE tenant_id = '{ApiFactory.Tenant.Value}' AND instrument = 'Plaque' AND currency = 'GBP'", connection).ExecuteNonQueryAsync();

        Assert.False(broken!.Consistent);
        Assert.Equal(5m, broken.Lines.Single(l => l is { Instrument: "Plaque", Currency: "GBP" }).Difference);
        Assert.True((await makerClient.GetFromJsonAsync<Sgt.Modules.Finance.Application.Treasury.VaultConsistency>("/api/v1/vault/consistency"))!.Consistent);
    }

    private async Task<Sgt.Modules.Finance.Contracts.CageFlowTotals> TodayFlows()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var summary = await scope.ServiceProvider.GetRequiredService<Sgt.Modules.Finance.Contracts.IDailyCageQuery>().For(ApiFactory.Tenant, BusinessDay.For(clock.LocalToday()), default);
        return summary.Flows!.SingleOrDefault(f => f.Currency == "TRY") ?? new Sgt.Modules.Finance.Contracts.CageFlowTotals("TRY", 0, 0, 0, 0, 0, 0, 0);
    }

    private async Task<Guid> Seed(Guid player, decimal amount)
    {
        var comp = Guid.NewGuid();
        await using var connection = await Open();
        await using var command = new NpgsqlCommand($@"INSERT INTO finance.cash_comp_payouts
            (tenant_id, comp_id, player_id, kind, currency, amount, try_rate, try_amount, actor_id, terminal, reason_code, correlation_id, granted_at, received_at, status)
            VALUES ('{ApiFactory.Tenant.Value}', '{comp}', '{player}', 'Cash', 'TRY', {amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}, 1, {amount.ToString(System.Globalization.CultureInfo.InvariantCulture)},
            gen_random_uuid(), 'HOST-1', 'COMP', gen_random_uuid(), now(), now(), 'Pending')", connection);
        await command.ExecuteNonQueryAsync();
        return comp;
    }

    private static Task<HttpResponseMessage> Pay(HttpClient client, Guid comp, Guid shiftId) =>
        client.PostAsJsonAsync($"/api/v1/cash-comps/{comp}/payment", new { shiftId, reasonCode = "COMP" });

    private async Task<(HttpClient Cashier, HttpClient Manager)> Staff()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var cashier = UserId.New();
        var manager = UserId.New();
        foreach (var user in new[] { cashier, manager })
        {
            await api.AddUser(user);
        }

        await TestRoles.GrantTo(admin, cashier, "player.profile:create", "cage.shift:open", "cage.summary:view", "cage.comp_payout:pay", "cage.comp_payout:view",
            "account.buyin:record", "account.cashout:execute", "marker.issue:request", "marker.repayment:record");
        await TestRoles.GrantTo(admin, manager, "cage.comp_payout:approve", "marker.issue:approve");
        return (Terminal(api.ClientFor(cashier)), Terminal(api.ClientFor(manager)));
    }

    private static HttpClient Terminal(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", $"FIN-{Interlocked.Increment(ref _terminal)}");
        return client;
    }

    private static async Task<Guid> RegisterPlayer(HttpClient cashier) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Artik", lastName = "Deneme", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"A{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;

    private static async Task<Guid> OpenShift(HttpClient cashier)
    {
        var opened = await cashier.PostAsJsonAsync("/api/v1/cage/shifts", new
        {
            opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 100_000m }, new { instrument = "Chips", currency = "TRY", amount = 100_000m } },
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
