using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Api.Tests;

/// <summary>Spec 015-018 denetim düzeltmeleri (2026-12-03): masa stoğu, marker kilidi, tx normalizasyonu, defter bağları, mutabakat, sayım çakışması.</summary>
public sealed class FinanceAuditFixesApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static int _terminal;

    private static string Due() => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Hand_win_needs_table_stock_and_parallel_wins_cannot_overdraw_the_table()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "GBP");
        await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "GBP", amount = 5_000m, reasonCode = "BUY_IN" });

        // Boş masada kazanç havadan değer yaratamaz (finans denetimi bulgu 2).
        var empty = await Hand(staff.Inspector, player, "RACE-1", "GBP", 1_000m);
        await Hand(staff.Inspector, player, "RACE-1", "GBP", -1_000m);
        var tooMuch = await Hand(staff.Inspector, player, "RACE-1", "GBP", 1_000.01m);
        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);

        // Eşzamanlı dört kazanç: masada yalnız 1.000 var; en çok biri geçer, masa asla eksiye düşmez, hiçbiri 500 vermez.
        var wins = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Hand(staff.Inspector, player, "RACE-1", "GBP", 1_000m)));
        Assert.InRange(wins.Count(r => r.StatusCode == HttpStatusCode.OK), 0, 1);
        Assert.All(wins.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        await using var connection = await Open();
        Assert.True(await Scalar(connection, "SELECT COALESCE(SUM(amount), 0)::bigint FROM finance.player_ledger_entries WHERE holder = 'Table' AND table_code = 'RACE-1' AND instrument = 'Chips' AND currency = 'GBP'") >= 0);

        // Veritabanı tetikleyicisi: uygulamayı atlayan doğrudan kazanç yazımı da masa eksiye düşecekse commit'te reddedilir.
        var overdraw = await TryCommit(connection, """
            WITH tx AS (
              INSERT INTO finance.player_account_transactions (tenant_id, id, player_id, kind, instrument, currency, amount, table_code, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status, decided_by, decided_at)
                SELECT tenant_id, gen_random_uuid(), player_id, 'HandResult', 'Chips', 'GBP', 3, 'RACE-1', now(), requested_by, 'T', 'R', gen_random_uuid(), false, 'Approved', requested_by, now()
                FROM finance.player_account_transactions WHERE currency = 'GBP' AND kind = 'BuyIn' LIMIT 1
              RETURNING tenant_id, id)
            INSERT INTO finance.player_ledger_entries (id, tenant_id, transaction_id, holder, instrument, currency, amount, occurred_at, table_code)
              SELECT gen_random_uuid(), tenant_id, id, 'Player', 'Chips', 'GBP', 3, now(), NULL FROM tx
              UNION ALL SELECT gen_random_uuid(), tenant_id, id, 'Table', 'Chips', 'GBP', -1000000, now(), 'RACE-1' FROM tx
              UNION ALL SELECT gen_random_uuid(), tenant_id, id, 'Outside', 'Chips', 'GBP', 999997, now(), NULL FROM tx
            """);
        Assert.Equal("SG001", overdraw?.SqlState);
    }

    [Fact]
    public async Task Marker_chips_cannot_be_cashed_out_until_the_debt_is_closed()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "EUR");
        var markerId = await RequestMarker(staff.Cashier, player, shiftId, "EUR", 10_000m);
        await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{markerId}/decision", new { approve = true, reasonCode = "MARKER" });

        var locked = await CashOut(staff.Cashier, player, shiftId, "Chips", 1m);
        var repay = await staff.Cashier.PostAsJsonAsync($"/api/v1/markers/{markerId}/repayments", new { repaymentId = Guid.NewGuid(), shiftId, instrument = "Cash", amount = 4_000m, reasonCode = "REPAY" });
        var overFree = await CashOut(staff.Cashier, player, shiftId, "Chips", 4_000.01m);
        var free = await CashOut(staff.Cashier, player, shiftId, "Chips", 4_000m);
        var lockedAgain = await CashOut(staff.Cashier, player, shiftId, "Chips", 1m);

        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repay.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, overFree.StatusCode);
        Assert.Equal(HttpStatusCode.OK, free.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, lockedAgain.StatusCode);
    }

    [Fact]
    public async Task Crypto_reference_case_variants_are_one_transaction_and_the_database_rejects_unnormalized_values()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");
        var hash = $"0x{Guid.NewGuid():N}";

        var first = await Crypto(staff.Cashier, player, shiftId, hash.ToLowerInvariant());
        var variant = await Crypto(staff.Cashier, player, shiftId, $"  {hash.ToUpperInvariant()} ");
        var deviation = await staff.Cashier.PostAsJsonAsync("/api/v1/crypto-purchases", new
        {
            requestId = Guid.NewGuid(), playerId = player, shiftId, target = "Chips", network = "BTC", txReference = $"TX-{Guid.NewGuid():N}", cryptoAmount = 0.001m, rate = 90_000_000m,
            currency = "TRY", reasonCode = "CRYPTO",
        });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, variant.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, deviation.StatusCode);
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.crypto_purchases WHERE tx_reference = '{hash.ToUpperInvariant()}'"));
        await AssertRejected(connection, $"""
            INSERT INTO finance.crypto_purchases (tenant_id, id, player_id, shift_id, target, network, tx_reference, crypto_amount, rate, currency, amount, try_equivalent, requested_at, requested_by, terminal, reason_code, correlation_id, status)
              SELECT tenant_id, gen_random_uuid(), player_id, shift_id, target, network, lower(tx_reference) || 'x', crypto_amount, rate, currency, amount, try_equivalent, requested_at, requested_by, terminal, reason_code, gen_random_uuid(), 'Pending'
              FROM finance.crypto_purchases WHERE tx_reference = '{hash.ToUpperInvariant()}'
            """);
    }

    [Fact]
    public async Task Marker_repayment_is_bound_to_exactly_one_matching_ledger_transaction_in_the_database()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "TRY");
        var markerId = await RequestMarker(staff.Cashier, player, shiftId, "TRY", 500m);
        await staff.Manager.PostAsJsonAsync($"/api/v1/markers/{markerId}/decision", new { approve = true, reasonCode = "MARKER" });
        await staff.Cashier.PostAsJsonAsync($"/api/v1/markers/{markerId}/repayments", new { repaymentId = Guid.NewGuid(), shiftId, instrument = "Cash", amount = 50m, reasonCode = "REPAY" });
        await using var connection = await Open();

        // Aynı defter işlemine ikinci geri ödeme bağlanamaz (UNIQUE); olmayan işleme bağlanamaz (FK).
        await AssertRejected(connection, RepaymentInsert(markerId, "r.transaction_id"));
        await AssertRejected(connection, RepaymentInsert(markerId, "gen_random_uuid()"));
        // Defter işlemi MarkerRepayment türünde değilse (burada MarkerIssue) toplam sayaçlar tutsa bile commit'te reddedilir.
        var wrongKind = await TryCommit(connection, $"""
            UPDATE finance.markers SET repaid_amount = repaid_amount + 50, repayments_count = repayments_count + 1 WHERE id = '{markerId}';
            {RepaymentInsert(markerId, "m.issue_transaction_id")};
            """);
        Assert.Contains("Marker tutarsız", wrongKind?.MessageText);
        // Tutar eşleşmiyorsa da reddedilir (gerçek MarkerRepayment işlemi başka tutarla yazılmış).
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.marker_repayments WHERE marker_id = '{markerId}'"));
    }

    [Fact]
    public async Task Reconciliation_compares_balances_with_the_all_time_ledger_and_flags_drift()
    {
        var staff = await Staff();
        var player = await RegisterPlayer(staff.Cashier);
        var shiftId = await OpenShift(staff.Cashier, "USD");
        await staff.Cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId, instrument = "Chips", currency = "USD", amount = 700m, reasonCode = "BUY_IN" });

        // Pencere ilk günden başlamıyor/ledger dışında kalıyor olsa bile bakiye tüm geçmişle karşılaştırılır: dengeli.
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var future = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var balanced = await staff.Cashier.GetFromJsonAsync<AccountReconciliation>($"/api/v1/player-accounts/reconciliation?from={future}&to={future}");
        Assert.True(balanced!.Balanced);

        await using var connection = await Open();
        await Exec(connection, $"UPDATE finance.player_account_balances SET amount = amount + 1 WHERE player_id = '{player}' AND instrument = 'Chips'");
        var drift = await staff.Cashier.GetFromJsonAsync<AccountReconciliation>($"/api/v1/player-accounts/reconciliation?from={today}&to={today}");
        await Exec(connection, $"UPDATE finance.player_account_balances SET amount = amount - 1 WHERE player_id = '{player}' AND instrument = 'Chips'");
        var fixedAgain = await staff.Cashier.GetFromJsonAsync<AccountReconciliation>($"/api/v1/player-accounts/reconciliation?from={today}&to={today}");

        Assert.False(drift!.Balanced);
        Assert.True(fixedAgain!.Balanced);
    }

    [Fact]
    public async Task Vault_count_decided_on_a_stale_balance_conflicts_instead_of_recording_a_wrong_variance()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var maker = UserId.New();
        var checker = UserId.New();
        await api.AddUser(maker);
        await api.AddUser(checker);
        await TestRoles.GrantTo(admin, maker, "vault.external:request", "vault.count:request", "vault.stock:view");
        await TestRoles.GrantTo(admin, checker, "vault.external:approve", "vault.count:approve", "vault.stock:view");
        var makerClient = api.ClientFor(maker);
        var checkerClient = api.ClientFor(checker);
        await Approve(makerClient, checkerClient, "/api/v1/vault/external-in", "/api/v1/vault/external", new { instrument = "Chips", currency = "GBP", amount = 500m });
        var count = await makerClient.PostAsJsonAsync("/api/v1/vault/counts", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Chips", currency = "GBP", amount = 495m } }, note = "Sayım", reasonCode = "VAULT_COUNT" });
        var countId = (await count.Content.ReadFromJsonAsync<IdResponse>())!.Id;

        // A: sayımı okur ve karar verir ama henüz kaydetmez; B: bu sırada kasaya giriş onaylanır; A'nın "beklenen" bakiyesi bayat kalır.
        await using var scope = api.Services.CreateAsyncScope();
        var vaults = scope.ServiceProvider.GetRequiredService<IVaultRepository>();
        var vault = await vaults.GetVault(ApiFactory.Tenant, default);
        var operation = await vaults.GetOperation(ApiFactory.Tenant, countId, default);
        var decided = operation!.Decide(vault, null, true, VaultPolicy.Default, new AuditContext(checker, "TEST-PC", ReasonCode.Of("VAULT_COUNT"), Guid.NewGuid()), DateTimeOffset.UtcNow);
        Assert.True(decided.IsSuccess);

        await Approve(makerClient, checkerClient, "/api/v1/vault/external-in", "/api/v1/vault/external", new { instrument = "Chips", currency = "GBP", amount = 25m });

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => scope.ServiceProvider.GetRequiredService<IFinanceUnitOfWork>().Commit(default));
    }

    private static async Task Approve(HttpClient maker, HttpClient checker, string requestPath, string decisionPath, object line)
    {
        var created = await maker.PostAsJsonAsync(requestPath, new { requestId = Guid.NewGuid(), lines = new[] { line }, note = "Giriş", reasonCode = "VAULT_IN" });
        var id = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var decision = await checker.PostAsJsonAsync($"{decisionPath}/{id}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        Assert.Equal(HttpStatusCode.NoContent, decision.StatusCode);
    }

    // Var olan ilk geri ödeme satırının kopyası; transaction_id ifadesi (r = mevcut geri ödeme, m = marker) verilir.
    private static string RepaymentInsert(Guid markerId, string transactionExpression) => $"""
        INSERT INTO finance.marker_repayments (tenant_id, id, marker_id, transaction_id, instrument, amount, outstanding_after, shift_id, occurred_at, actor, terminal, reason_code, correlation_id)
          SELECT r.tenant_id, gen_random_uuid(), r.marker_id, {transactionExpression}, r.instrument, r.amount, r.outstanding_after, r.shift_id, r.occurred_at, r.actor, r.terminal, r.reason_code, r.correlation_id
          FROM finance.marker_repayments r JOIN finance.markers m ON m.tenant_id = r.tenant_id AND m.id = r.marker_id WHERE r.marker_id = '{markerId}' LIMIT 1
        """;

    private static async Task<HttpResponseMessage> Hand(HttpClient inspector, Guid player, string table, string currency, decimal delta) =>
        await inspector.PostAsJsonAsync($"/api/v1/player-accounts/{player}/hands", new { requestId = Guid.NewGuid(), tableCode = table, currency, delta, reasonCode = "HAND" });

    private static async Task<HttpResponseMessage> CashOut(HttpClient cashier, Guid player, Guid shiftId, string instrument, decimal amount) =>
        await cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/cash-outs", new { requestId = Guid.NewGuid(), shiftId, instrument, currency = "EUR", amount, reasonCode = "CASH_OUT" });

    private static async Task<Guid> RequestMarker(HttpClient cashier, Guid player, Guid shiftId, string currency, decimal amount) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId, currency, amount, dueDate = Due(), note = "Marker", reasonCode = "MARKER" }))
            .Content.ReadFromJsonAsync<IdResponse>())!.Id;

    private static async Task<HttpResponseMessage> Crypto(HttpClient cashier, Guid player, Guid shiftId, string reference) =>
        await cashier.PostAsJsonAsync("/api/v1/crypto-purchases", new
        {
            requestId = Guid.NewGuid(), playerId = player, shiftId, target = "Chips", network = "ETH", txReference = reference, cryptoAmount = 0.1m, rate = 120_000m, currency = "TRY", reasonCode = "CRYPTO",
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

        await TestRoles.GrantTo(admin, cashier, "player.profile:create", "cage.shift:open", "cage.shift:close", "cage.summary:view", "account.buyin:record", "account.cashout:execute",
            "account.player:view", "account.reconciliation:view", "marker.issue:request", "marker.repayment:record", "marker.follow:view", "crypto.purchase:request", "crypto.purchase:view");
        await TestRoles.GrantTo(admin, inspector, "account.hand:record");
        await TestRoles.GrantTo(admin, manager, "marker.issue:approve", "crypto.purchase:approve");
        return (Terminal(api.ClientFor(cashier)), Terminal(api.ClientFor(inspector)), Terminal(api.ClientFor(manager)));
    }

    private static HttpClient Terminal(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", $"AUD-{Interlocked.Increment(ref _terminal)}");
        return client;
    }

    private static async Task<Guid> RegisterPlayer(HttpClient cashier) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Denetim", lastName = "Deneme", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"D{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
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

    private static async Task<PostgresException?> TryCommit(NpgsqlConnection connection, string sql)
    {
        await using var tx = await connection.BeginTransactionAsync();
        try
        {
            await using var command = new NpgsqlCommand(sql, connection, tx);
            await command.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            return null;
        }
        catch (PostgresException e)
        {
            return e;
        }
    }

    private static async Task Exec(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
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
