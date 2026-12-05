using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Finance.Application.Treasury;

namespace Sgt.Api.Tests;

/// <summary>Spec 015 (ana kasa) ve Spec 016 (çekmece devri) uçtan uca ve veritabanı güvenceleri.</summary>
public sealed class VaultApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Vault_stock_and_drawer_transfer_end_to_end_with_four_eyes_and_idempotency()
    {
        var (maker, checker) = await Users("vault.external:request", "vault.transfer:request", "vault.count:request", "cage.shift:open", "cage.shift:close", "cage.summary:view");
        var makerClient = api.ClientFor(maker);
        var checkerClient = api.ClientFor(checker);

        var requestId = Guid.NewGuid();
        var body = new { requestId, lines = new[] { new { instrument = "Cash", currency = "TRY", amount = 10_000m }, new { instrument = "Plaque", currency = "EUR", amount = 5_000m } }, note = "Banka çekimi", reasonCode = "VAULT_IN" };
        var created = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", body);
        var repeat = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", body);
        var mismatch = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new { requestId, lines = new[] { new { instrument = "Cash", currency = "TRY", amount = 1m } }, note = "x", reasonCode = "VAULT_IN" });
        var opId = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var self = await makerClient.PostAsJsonAsync($"/api/v1/vault/external/{opId}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        var wrongFamily = await checkerClient.PostAsJsonAsync($"/api/v1/vault/transfers/{opId}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        var approved = await checkerClient.PostAsJsonAsync($"/api/v1/vault/external/{opId}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        var twice = await checkerClient.PostAsJsonAsync($"/api/v1/vault/external/{opId}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        var stock = await makerClient.GetFromJsonAsync<VaultStock>("/api/v1/vault/stock");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(opId, (await repeat.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongFamily.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Contains(stock!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Amount == 10_000m);
        Assert.Contains(stock.Balances, b => b.Instrument == "Plaque" && b.Currency == "EUR" && b.Amount == 5_000m);

        var above = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Cash", currency = "EUR", amount = 200_000m } }, note = "x", reasonCode = "VAULT_IN" });
        Assert.Equal(HttpStatusCode.Conflict, above.StatusCode);

        // Spec 016: çekmece devri.
        var shiftId = (await (await makerClient.PostAsJsonAsync("/api/v1/cage/shifts", new
        {
            opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 1_000m } }, reasonCode = "SHIFT_START",
        })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var issue = await makerClient.PostAsJsonAsync("/api/v1/vault/transfers/issues", new
        {
            requestId = Guid.NewGuid(), shiftId, lines = new[] { new { instrument = "Cash", currency = "TRY", amount = 4_000m } }, note = "Dolum", reasonCode = "DRAWER_FILL",
        });
        var issueId = (await issue.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var beforeApproval = await makerClient.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shiftId}");
        var issueApproved = await checkerClient.PostAsJsonAsync($"/api/v1/vault/transfers/{issueId}/decision", new { approve = true, reasonCode = "DRAWER_FILL" });
        var afterApproval = await makerClient.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shiftId}");
        var overReturn = await makerClient.PostAsJsonAsync("/api/v1/vault/transfers/returns", new
        {
            requestId = Guid.NewGuid(), shiftId, lines = new[] { new { instrument = "Cash", currency = "TRY", amount = 5_000.01m } }, note = "İade", reasonCode = "DRAWER_RETURN",
        });
        var back = await makerClient.PostAsJsonAsync("/api/v1/vault/transfers/returns", new
        {
            requestId = Guid.NewGuid(), shiftId, lines = new[] { new { instrument = "Cash", currency = "TRY", amount = 1_000m } }, note = "İade", reasonCode = "DRAWER_RETURN",
        });
        var backId = (await back.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await checkerClient.PostAsJsonAsync($"/api/v1/vault/transfers/{backId}/decision", new { approve = true, reasonCode = "DRAWER_RETURN" });
        var finalSummary = await makerClient.GetFromJsonAsync<ShiftSummary>($"/api/v1/cage/shifts/{shiftId}");
        var stockAfter = await makerClient.GetFromJsonAsync<VaultStock>("/api/v1/vault/stock");
        var lateId = await PendingReturn(makerClient, shiftId);
        var close = await makerClient.PostAsJsonAsync($"/api/v1/cage/shifts/{shiftId}/close", new
        {
            counted = new[] { new { instrument = "Cash", currency = "TRY", amount = 4_000m } }, note = (string?)null, reasonCode = "SHIFT_END",
        });
        var late = await checkerClient.PostAsJsonAsync($"/api/v1/vault/transfers/{lateId}/decision", new { approve = true, reasonCode = "LATE" });

        Assert.Equal(HttpStatusCode.Created, issue.StatusCode);
        Assert.Contains(beforeApproval!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Expected == 1_000m);
        Assert.Equal(HttpStatusCode.NoContent, issueApproved.StatusCode);
        Assert.Contains(afterApproval!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Expected == 5_000m);
        Assert.Equal(HttpStatusCode.Conflict, overReturn.StatusCode);
        Assert.Contains(finalSummary!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Expected == 4_000m);
        Assert.Contains(stockAfter!.Balances, b => b.Instrument == "Cash" && b.Currency == "TRY" && b.Amount == 7_000m);
        Assert.Equal(HttpStatusCode.NoContent, close.StatusCode); // sayım, devirleri içeren beklenen bakiyeyle birebir
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);

        var page = await makerClient.GetFromJsonAsync<VaultOperationPage>("/api/v1/vault/operations?status=Approved&limit=2");
        Assert.Equal(2, page!.Items.Count);
        Assert.NotNull(page.NextCursor);
        var next = await makerClient.GetFromJsonAsync<VaultOperationPage>($"/api/v1/vault/operations?status=Approved&limit=50&cursor={page.NextCursor}");
        Assert.DoesNotContain(next!.Items, i => page.Items.Any(p => p.Id == i.Id));
        Assert.Equal(HttpStatusCode.BadRequest, (await makerClient.GetAsync("/api/v1/vault/operations?status=Nope")).StatusCode);
    }

    [Fact]
    public async Task Count_records_variance_and_requires_a_second_person()
    {
        var (maker, checker) = await Users("vault.external:request", "vault.count:request");
        var makerClient = api.ClientFor(maker);
        var checkerClient = api.ClientFor(checker);
        var fund = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Chips", currency = "USD", amount = 500m } }, note = "Chip teslimi", reasonCode = "VAULT_IN" });
        await checkerClient.PostAsJsonAsync($"/api/v1/vault/external/{(await fund.Content.ReadFromJsonAsync<IdResponse>())!.Id}/decision", new { approve = true, reasonCode = "VAULT_IN" });

        var count = await makerClient.PostAsJsonAsync("/api/v1/vault/counts", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Chips", currency = "USD", amount = 495m } }, note = "Sayım", reasonCode = "VAULT_COUNT" });
        var countId = (await count.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var self = await makerClient.PostAsJsonAsync($"/api/v1/vault/counts/{countId}/decision", new { approve = true, reasonCode = "VAULT_COUNT" });
        var ok = await checkerClient.PostAsJsonAsync($"/api/v1/vault/counts/{countId}/decision", new { approve = true, reasonCode = "VAULT_COUNT" });
        var list = await makerClient.GetFromJsonAsync<VaultOperationPage>("/api/v1/vault/operations?kind=Count");

        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Contains(list!.Items.Single(i => i.Id == countId).CountResults, r => r.Currency == "USD" && r.Expected == 500m && r.Counted == 495m && r.Variance == -5m);
    }

    [Fact]
    public async Task Parallel_approvals_cannot_spend_the_same_vault_stock_twice()
    {
        var (maker, checker) = await Users("vault.external:request");
        var makerClient = api.ClientFor(maker);
        var fund = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Cash", currency = "GBP", amount = 100m } }, note = "Giriş", reasonCode = "VAULT_IN" });
        await api.ClientFor(checker).PostAsJsonAsync($"/api/v1/vault/external/{(await fund.Content.ReadFromJsonAsync<IdResponse>())!.Id}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        var outs = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var r = await makerClient.PostAsJsonAsync("/api/v1/vault/external-out", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Cash", currency = "GBP", amount = 100m } }, note = "Çıkış", reasonCode = "VAULT_OUT" });
            outs.Add((await r.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        }

        var results = await Task.WhenAll(outs.Select(id => api.ClientFor(checker).PostAsJsonAsync($"/api/v1/vault/external/{id}/decision", new { approve = true, reasonCode = "VAULT_OUT" })));
        var stock = await makerClient.GetFromJsonAsync<VaultStock>("/api/v1/vault/stock");

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.DoesNotContain(stock!.Balances, b => b.Instrument == "Cash" && b.Currency == "GBP" && b.Amount != 0m);
    }

    [Fact]
    public async Task Parallel_requests_with_the_same_key_create_one_operation()
    {
        var (maker, _) = await Users("vault.external:request");
        var requestId = Guid.NewGuid();
        var body = new { requestId, lines = new[] { new { instrument = "Cash", currency = "USD", amount = 10m } }, note = "Aynı anahtar", reasonCode = "VAULT_IN" };

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => api.ClientFor(maker).PostAsJsonAsync("/api/v1/vault/external-in", body)));

        Assert.All(results, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        Assert.Contains(results, r => r.StatusCode == HttpStatusCode.Created);
        await using var connection = await Open();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.vault_operations WHERE id = '{requestId}'"));
    }

    [Fact]
    public async Task Database_guards_vault_records_append_only_balanced_and_header_frozen_after_decision()
    {
        var (maker, checker) = await Users("vault.external:request");
        var makerClient = api.ClientFor(maker);
        var pending = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Cash", currency = "EUR", amount = 20m } }, note = "Korumalı", reasonCode = "VAULT_IN" });
        var pendingId = (await pending.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var decided = await makerClient.PostAsJsonAsync("/api/v1/vault/external-in", new { requestId = Guid.NewGuid(), lines = new[] { new { instrument = "Cash", currency = "EUR", amount = 30m } }, note = "Korumalı 2", reasonCode = "VAULT_IN" });
        var decidedId = (await decided.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        await api.ClientFor(checker).PostAsJsonAsync($"/api/v1/vault/external/{decidedId}/decision", new { approve = true, reasonCode = "VAULT_IN" });
        await using var connection = await Open();

        await AssertRejected(connection, $"UPDATE finance.vault_operations SET note = 'x' WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.vault_operations SET status = 'Pending' WHERE id = '{decidedId}'");
        await AssertRejected(connection, $"UPDATE finance.vault_operations SET status = 'Rejected' WHERE id = '{decidedId}'");
        await AssertRejected(connection, $"DELETE FROM finance.vault_operations WHERE id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.vault_operation_lines SET amount = 1 WHERE operation_id = '{pendingId}'");
        await AssertRejected(connection, $"DELETE FROM finance.vault_operation_lines WHERE operation_id = '{pendingId}'");
        await AssertRejected(connection, $"UPDATE finance.vault_ledger_entries SET amount = amount WHERE operation_id = '{decidedId}'");
        await AssertRejected(connection, $"DELETE FROM finance.vault_ledger_entries WHERE operation_id = '{decidedId}'");
        // Karar: aynı kişi onaylayamaz, tutar/negatif bakiye CHECK'leri.
        await AssertRejected(connection, $"UPDATE finance.vault_operations SET status = 'Approved', decided_by = requested_by, decided_at = now() WHERE id = '{pendingId}'");
        await AssertRejected(connection, "UPDATE finance.vault_balances SET amount = -1");
        // Dengesiz defter ve satırsız onay işlemin sonunda reddedilir.
        Assert.NotNull(await TryCommit(connection, $"""
            INSERT INTO finance.vault_operations (tenant_id, id, kind, note, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status)
              SELECT tenant_id, gen_random_uuid(), 'ExternalIn', 'n', now(), gen_random_uuid(), 'T', 'R', gen_random_uuid(), false, 'Pending' FROM finance.vault_operations WHERE id = '{pendingId}';
            """, unbalanced: pendingId));
        Assert.NotNull(await TryCommit(connection, $"""
            INSERT INTO finance.vault_operations (tenant_id, id, kind, note, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status, decided_by, decided_at)
              SELECT tenant_id, gen_random_uuid(), 'ExternalIn', 'n', now(), gen_random_uuid(), 'T', 'R', gen_random_uuid(), false, 'Approved', requested_by, now() FROM finance.vault_operations WHERE id = '{pendingId}';
            """, unbalanced: null));

        // Bakiye satırı = defter toplamı (mutabakat).
        Assert.Equal(0L, await Scalar(connection, """
            SELECT count(*) FROM finance.vault_balances b
            WHERE b.amount <> COALESCE((SELECT sum(e.amount) FROM finance.vault_ledger_entries e
                                        WHERE e.tenant_id = b.tenant_id AND e.account = 'Vault' AND e.instrument = b.instrument AND e.currency = b.currency), 0)
            """));
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    // Boş işlem komutu ve dengesiz (veya satırsız) kayıt eklemeyi dener; commit hatasını döner.
    private static async Task<PostgresException?> TryCommit(NpgsqlConnection connection, string insertOperation, Guid? unbalanced)
    {
        await using var tx = await connection.BeginTransactionAsync();
        try
        {
            await using var op = new NpgsqlCommand(insertOperation, connection, tx);
            await op.ExecuteNonQueryAsync();
            if (unbalanced is not null)
            {
                await using var entry = new NpgsqlCommand("""
                    INSERT INTO finance.vault_ledger_entries (id, tenant_id, operation_id, account, instrument, currency, amount)
                      SELECT gen_random_uuid(), tenant_id, id, 'Vault', 'Cash', 'TRY', 10 FROM finance.vault_operations ORDER BY requested_at DESC LIMIT 1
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

    private async Task<(UserId Maker, UserId Checker)> Users(params string[] makerPermissions)
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var maker = UserId.New();
        var checker = UserId.New();
        await api.AddUser(maker);
        await api.AddUser(checker);
        await TestRoles.GrantTo(admin, maker, [.. makerPermissions, "vault.stock:view"]);
        await TestRoles.GrantTo(admin, checker, "vault.external:approve", "vault.transfer:approve", "vault.count:approve", "vault.stock:view");
        return (maker, checker);
    }

    private static async Task<Guid> PendingReturn(HttpClient client, Guid shiftId)
    {
        var r = await client.PostAsJsonAsync("/api/v1/vault/transfers/returns", new
        {
            requestId = Guid.NewGuid(), shiftId, lines = new[] { new { instrument = "Cash", currency = "TRY", amount = 1m } }, note = "Geç", reasonCode = "DRAWER_RETURN",
        });
        return r.StatusCode == HttpStatusCode.Created ? (await r.Content.ReadFromJsonAsync<IdResponse>())!.Id : Guid.NewGuid();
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
