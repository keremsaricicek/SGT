using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Ports;

namespace Sgt.Api.Tests;

/// <summary>Spec 017 (oyuncu hesabı) uçtan uca, eşzamanlılık ve veritabanı güvenceleri.</summary>
public sealed class PlayerAccountApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static int _terminal;

    [Fact]
    public async Task Player_account_flow_end_to_end_with_discount_four_eyes_and_reconciliation()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "EUR");

        var buyInId = Guid.NewGuid();
        var chips = new { requestId = buyInId, shiftId, instrument = "Chips", currency = "EUR", amount = 10_000m, reasonCode = "BUY_IN" };
        var first = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", chips);
        var repeat = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", chips);
        var mismatch = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = buyInId, shiftId, instrument = "Chips", currency = "EUR", amount = 1m, reasonCode = "BUY_IN" });
        var plaque = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Plaque", currency = "EUR", amount = 5_000m, reasonCode = "BUY_IN" });
        var cashTarget = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Cash", currency = "EUR", amount = 1m, reasonCode = "BUY_IN" });
        var exchange = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/plaque-exchanges", new { requestId = Guid.NewGuid(), tableCode = "bj-1", currency = "EUR", amount = 2_000m, reasonCode = "PLAQUE" });
        var noTable = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/plaque-exchanges", new { requestId = Guid.NewGuid(), currency = "EUR", amount = 1m, reasonCode = "PLAQUE" });
        var loss = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "BJ-1", currency = "EUR", delta = -4_000m, reasonCode = "HAND" });
        var win = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "BJ-1", currency = "EUR", delta = 500m, reasonCode = "HAND" });
        var overdraw = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "BJ-1", currency = "EUR", delta = -9_000m, reasonCode = "HAND" });
        var account = await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal((await first.Content.ReadFromJsonAsync<AccountTransactionResult>())!.TransactionId, (await repeat.Content.ReadFromJsonAsync<AccountTransactionResult>())!.TransactionId);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.OK, plaque.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cashTarget.StatusCode);
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noTable.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loss.StatusCode);
        Assert.Equal(HttpStatusCode.OK, win.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, overdraw.StatusCode);
        Assert.Contains(account!.Balances, b => b.Instrument == "Chips" && b.Currency == "EUR" && b.Amount == 8_500m);
        Assert.Contains(account.Balances, b => b.Instrument == "Plaque" && b.Currency == "EUR" && b.Amount == 3_000m);

        // Discount: net kayıp 15.000 − 11.500 = 3.500, tavan %30 = 1.050; dört göz; kalan tavan tüketilir.
        var tooMuch = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "EUR", amount = 1_050.01m, note = "Kayıp iadesi", reasonCode = "DISCOUNT" });
        var requested = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "EUR", amount = 1_000m, note = "Kayıp iadesi", reasonCode = "DISCOUNT" });
        var discountId = (await requested.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var consumed = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "EUR", amount = 50.01m, note = "Kayıp iadesi", reasonCode = "DISCOUNT" });
        var self = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/discounts/{discountId}/decision", new { approve = true, reasonCode = "DISCOUNT" });
        var approved = await staff.Manager.PostAsJsonAsync($"/api/v1/player-accounts/discounts/{discountId}/decision", new { approve = true, reasonCode = "DISCOUNT" });
        var twice = await staff.Manager.PostAsJsonAsync($"/api/v1/player-accounts/discounts/{discountId}/decision", new { approve = true, reasonCode = "DISCOUNT" });
        var unknown = await staff.Manager.PostAsJsonAsync($"/api/v1/player-accounts/discounts/{Guid.NewGuid()}/decision", new { approve = true, reasonCode = "DISCOUNT" });

        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.Created, requested.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, consumed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        // Cash-out: chip + plak + discount nakdi; çekmece bakiyesi vardiya özetiyle tutar.
        var cashOutChips = await CashOut(staff.Cashier, player, shiftId, "Chips", "EUR", 8_500m);
        var cashOutPlaque = await CashOut(staff.Cashier, player, shiftId, "Plaque", "EUR", 3_000m);
        var cashOutDiscount = await CashOut(staff.Cashier, player, shiftId, "Cash", "EUR", 1_000m);
        var empty = await CashOut(staff.Cashier, player, shiftId, "Chips", "EUR", 0.01m);
        var final = await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}");
        var summary = await staff.Cashier.GetFromJsonAsync<Sgt.Modules.Finance.Application.Cage.ShiftSummary>($"/api/v1/cage/shifts/{shiftId}");
        var page = await staff.Cashier.GetFromJsonAsync<AccountTransactionPage>($"/api/v1/player-accounts/{player}/transactions?limit=3");
        var discounts = await staff.Cashier.GetFromJsonAsync<AccountTransactionPage>($"/api/v1/player-accounts/{player}/transactions?kind=Discount");

        Assert.Equal(HttpStatusCode.OK, cashOutChips.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cashOutPlaque.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cashOutDiscount.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        Assert.Empty(final!.Balances);
        // Açılış: nakit 100.000; buy-in +15.000; cash-out −8.500 −3.000 −1.000. Chip: 100.000 −10.000 +8.500; plak: 100.000 −5.000 +3.000 (plak bozdurma çekmeceye dokunmaz).
        Assert.Contains(summary!.Balances, b => b.Instrument == "Cash" && b.Currency == "EUR" && b.Expected == 102_500m);
        Assert.Contains(summary.Balances, b => b.Instrument == "Chips" && b.Currency == "EUR" && b.Expected == 98_500m);
        Assert.Contains(summary.Balances, b => b.Instrument == "Plaque" && b.Currency == "EUR" && b.Expected == 98_000m);
        Assert.Equal(3, page!.Items.Count);
        Assert.NotNull(page.NextCursor);
        Assert.Single(discounts!.Items, d => d.Status == "Approved" && d.DiscountPercent == 30m && d.LossBase == 3_500m);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.Cashier.GetAsync($"/api/v1/player-accounts/{player}/transactions?kind=Nope")).StatusCode);

        var reconciliation = await staff.Cashier.GetFromJsonAsync<AccountReconciliation>("/api/v1/player-accounts/reconciliation");
        Assert.True(reconciliation!.Balanced);
        Assert.All(reconciliation.Lines, l => Assert.Equal(0m, l.Difference));
        var eurChips = reconciliation.Lines.Single(l => l.Currency == "EUR" && l.Instrument == "Chips");
        Assert.Equal(0m, eurChips.Player);
        Assert.Equal(1_500m, eurChips.Table); // masa: +4.000 kayıp −500 kazanç −2.000 plak bozdurma
        Assert.Equal(-1_500m, eurChips.Drawer); // çekmece: −10.000 buy-in +8.500 cash-out
    }

    [Fact]
    public async Task Restricted_player_gets_no_new_value_but_can_cash_out_what_they_have()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "GBP");
        await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "GBP", amount = 1_000m, reasonCode = "BUY_IN" });
        await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "RL-1", currency = "GBP", delta = -400m, reasonCode = "HAND" });
        var ban = await staff.Manager.PostAsJsonAsync($"/api/v1/players/{player}/restrictions", new { type = "Banned", note = "kısıt", reasonCode = "SECURITY" });

        var buyIn = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "GBP", amount = 10m, reasonCode = "BUY_IN" });
        var win = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "RL-1", currency = "GBP", delta = 10m, reasonCode = "HAND" });
        var exchange = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/plaque-exchanges", new { requestId = Guid.NewGuid(), tableCode = "RL-1", currency = "GBP", amount = 1m, reasonCode = "PLAQUE" });
        var discount = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "GBP", amount = 1m, note = "x", reasonCode = "DISCOUNT" });
        var loss = await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "RL-1", currency = "GBP", delta = -100m, reasonCode = "HAND" });
        var cashOut = await CashOut(staff.Cashier, player, shiftId, "Chips", "GBP", 500m);
        var again = await CashOut(staff.Cashier, player, shiftId, "Chips", "GBP", 0.01m);

        Assert.Equal(HttpStatusCode.Created, ban.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, buyIn.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, win.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, exchange.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, discount.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loss.StatusCode); // olmuş bir oyunun hesaba işlenmesi
        Assert.Equal(HttpStatusCode.OK, cashOut.StatusCode); // istisna: mevcut bakiyeyi nakde çevirme
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Empty((await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}"))!.Balances);
    }

    [Fact]
    public async Task Parallel_cash_outs_cannot_spend_the_same_balance_twice_and_same_key_creates_one_transaction()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "USD");
        var key = Guid.NewGuid();
        var body = new { requestId = key, shiftId, instrument = "Chips", currency = "USD", amount = 100m, reasonCode = "BUY_IN" };

        var buyIns = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", body)));

        Assert.All(buyIns, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));
        Assert.Contains(buyIns, r => r.StatusCode == HttpStatusCode.OK);
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.player_account_transactions WHERE id = '{key}'"));

        var outs = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CashOut(staff.Cashier, player, shiftId, "Chips", "USD", 100m)));
        var account = await staff.Cashier.GetFromJsonAsync<PlayerAccountView>($"/api/v1/player-accounts/{player}");

        Assert.Equal(1, outs.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(outs.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Empty(account!.Balances);
    }

    [Fact]
    public async Task Database_guards_player_ledger_append_only_balanced_and_header_frozen_after_decision()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");
        await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "TRY", amount = 1_000m, reasonCode = "BUY_IN" });
        await staff.Inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = "GD-1", currency = "TRY", delta = -600m, reasonCode = "HAND" });
        var pending = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "TRY", amount = 100m, note = "Korumalı", reasonCode = "DISCOUNT" });
        var pendingId = (await pending.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var decided = await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/discounts", new { requestId = Guid.NewGuid(), currency = "TRY", amount = 20m, note = "Korumalı 2", reasonCode = "DISCOUNT" });
        var decidedId = (await decided.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await staff.Manager.PostAsJsonAsync($"/api/v1/player-accounts/discounts/{decidedId}/decision", new { approve = true, reasonCode = "DISCOUNT" });
        await using var connection = await Open();

        await AssertRejected(connection, $"UPDATE finance.player_account_transactions SET note = 'x' WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.player_account_transactions SET amount = 1 WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.player_account_transactions SET status = 'Pending' WHERE id = '{decidedId}'");
        await AssertRejected(connection, $"UPDATE finance.player_account_transactions SET status = 'Rejected' WHERE id = '{decidedId}'");
        await AssertRejected(connection, $"DELETE FROM finance.player_account_transactions WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.player_ledger_entries SET amount = amount WHERE transaction_id = '{decidedId}'");
        await AssertRejected(connection, $"DELETE FROM finance.player_ledger_entries WHERE transaction_id = '{decidedId}'");
        await AssertRejected(connection, $"UPDATE finance.player_account_transactions SET status = 'Approved', decided_by = requested_by, decided_at = now() WHERE id = '{pendingId}'");
        await AssertRejected(connection, "UPDATE finance.player_account_balances SET amount = -1");
        // Dengesiz defter ve satırsız onay işlemin sonunda reddedilir.
        Assert.NotNull(await TryCommit(connection, $"""
            INSERT INTO finance.player_account_transactions (tenant_id, id, player_id, kind, instrument, currency, amount, table_code, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status, decided_by, decided_at)
              SELECT tenant_id, gen_random_uuid(), player_id, 'HandResult', 'Chips', 'TRY', 10, 'T', now(), requested_by, 'T', 'R', gen_random_uuid(), false, 'Approved', requested_by, now() FROM finance.player_account_transactions WHERE id = '{pendingId}';
            """, unbalanced: true));
        Assert.NotNull(await TryCommit(connection, $"""
            INSERT INTO finance.player_account_transactions (tenant_id, id, player_id, kind, instrument, currency, amount, table_code, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status, decided_by, decided_at)
              SELECT tenant_id, gen_random_uuid(), player_id, 'HandResult', 'Chips', 'TRY', 10, 'T', now(), requested_by, 'T', 'R', gen_random_uuid(), false, 'Approved', requested_by, now() FROM finance.player_account_transactions WHERE id = '{pendingId}';
            """, unbalanced: false));

        // Oyuncu bakiyesi = defter toplamı; çekmece satırları vardiya bakiyesine yansır.
        Assert.Equal(0L, await Scalar(connection, """
            SELECT count(*) FROM finance.player_account_balances b
            WHERE b.amount <> COALESCE((SELECT sum(e.amount) FROM finance.player_ledger_entries e JOIN finance.player_account_transactions t
                                          ON t.tenant_id = e.tenant_id AND t.id = e.transaction_id
                                        WHERE e.tenant_id = b.tenant_id AND t.player_id = b.player_id AND e.holder = 'Player' AND e.instrument = b.instrument AND e.currency = b.currency), 0)
            """));
    }

    private static async Task<HttpResponseMessage> CashOut(HttpClient cashier, Guid player, Guid shiftId, string instrument, string currency, decimal amount) =>
        await cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/cash-outs", new { requestId = Guid.NewGuid(), shiftId, instrument, currency, amount, reasonCode = "CASH_OUT" });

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

        await TestRoles.GrantTo(admin, cashier, "player.profile:create", "cage.shift:open", "cage.shift:close", "cage.summary:view",
            "account.buyin:record", "account.cashout:execute", "account.discount:request", "account.player:view", "account.reconciliation:view");
        await TestRoles.GrantTo(admin, inspector, "account.hand:record", "account.plaque:exchange");
        await TestRoles.GrantTo(admin, manager, "account.discount:approve", "player.restrictions:add");
        return (Terminal(api.ClientFor(cashier)), Terminal(api.ClientFor(inspector)), Terminal(api.ClientFor(manager)));
    }

    private static HttpClient Terminal(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", $"ACC-{Interlocked.Increment(ref _terminal)}");
        return client;
    }

    private static async Task<Guid> RegisterPlayer(HttpClient cashier) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Hesap", lastName = "Deneme", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"H{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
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

    private static async Task<PostgresException?> TryCommit(NpgsqlConnection connection, string insertTransaction, bool unbalanced)
    {
        await using var tx = await connection.BeginTransactionAsync();
        try
        {
            await using var op = new NpgsqlCommand(insertTransaction, connection, tx);
            await op.ExecuteNonQueryAsync();
            if (unbalanced)
            {
                await using var entry = new NpgsqlCommand("""
                    INSERT INTO finance.player_ledger_entries (id, tenant_id, transaction_id, holder, instrument, currency, amount, occurred_at)
                      SELECT gen_random_uuid(), tenant_id, id, 'Player', 'Chips', 'TRY', 10, now() FROM finance.player_account_transactions ORDER BY requested_at DESC LIMIT 1
                    """, connection, tx);
                await entry.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException e)
        {
            return e;
        }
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
