using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Mapping;
using Sgt.Modules.Accounting.Application.Ports;

namespace Sgt.Api.Tests;

/// <summary>Spec 052: varsayılan eşleme tohumu (dört göz) ve dönem yeniden açma; gerçek PostgreSQL'de tetikleyici ve kısıtlarla.</summary>
public sealed class AccountingReopenAndDefaultsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    private static readonly string[] Permissions =
    [
        "accounting.chart:define", "accounting.journal:post", "accounting.mapping:propose", "accounting.mapping:approve", "accounting.mapping:view",
        "accounting.period:close", "accounting.period:view", "accounting.period:reopen", "accounting.period:reopen_approve", "accounting.trial_balance:view",
    ];

    private async Task<HttpClient> Staff()
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, Permissions);
        return api.ClientFor(user);
    }

    private static string Code() => $"{Random.Shared.Next(100, 999)}{Random.Shared.Next(1000, 9999)}";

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

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Defaults_are_proposed_pending_and_only_a_different_user_can_approve_them()
    {
        var proposer = await Staff();
        var approver = await Staff();
        Assert.Equal(HttpStatusCode.OK, (await proposer.PostAsJsonAsync("/api/v1/accounting/accounts/seed-standard", new { reasonCode = "ACC" })).StatusCode);

        var first = await proposer.PostAsJsonAsync("/api/v1/accounting/mappings/propose-defaults", new { reasonCode = "DEFAULT_MAPPING" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var summary = (await first.Content.ReadFromJsonAsync<DefaultMappingsResult>())!;
        Assert.Empty(summary.SkippedInvalid);
        Assert.Equal(DefaultMappingCatalog.All.Count, summary.Proposed + summary.AlreadyMapped + summary.PendingProposal);

        // Öneren kendi önerisini onaylayamaz (hiçbiri onaylanmaz); farklı kullanıcı onaylar.
        var self = (await (await proposer.PostAsJsonAsync("/api/v1/accounting/mappings/approve-defaults", new { reasonCode = "DEFAULT_MAPPING" })).Content.ReadFromJsonAsync<ApproveDefaultsResult>())!;
        Assert.Equal(0, self.Approved);
        var doneResponse = await approver.PostAsJsonAsync("/api/v1/accounting/mappings/approve-defaults", new { reasonCode = "DEFAULT_MAPPING" });
        Assert.True(doneResponse.IsSuccessStatusCode, await doneResponse.Content.ReadAsStringAsync());
        var done = (await doneResponse.Content.ReadFromJsonAsync<ApproveDefaultsResult>())!;
        Assert.True(done.Approved >= summary.Proposed, $"{summary} | {self} | {done}");

        var keys = (await approver.GetFromJsonAsync<List<SourceKeyInfo>>("/api/v1/accounting/mappings/source-keys"))!.Select(k => k.Key).ToHashSet();
        var active = (await approver.GetFromJsonAsync<List<MappingView>>("/api/v1/accounting/mappings"))!.Select(m => m.SourceKey).ToHashSet();
        Assert.Subset(active, keys);

        var again = (await (await proposer.PostAsJsonAsync("/api/v1/accounting/mappings/propose-defaults", new { reasonCode = "DEFAULT_MAPPING" })).Content.ReadFromJsonAsync<DefaultMappingsResult>())!;
        Assert.Equal(0, again.Proposed);

        await using var connection = await Open();
        Assert.Equal(0L, await Scalar(connection, $"SELECT count(*) FROM accounting.mapping_proposals WHERE tenant_id = '{ApiFactory.Tenant.Value}' AND reason_code = 'DEFAULT_MAPPING' AND decided_by = actor_id"));
    }

    [Fact]
    public async Task Period_reopening_is_four_eyes_audited_opens_the_period_and_keeps_the_lock_row()
    {
        var maker = await Staff();
        var checker = await Staff();
        var (debit, credit) = (Code(), Code());
        await maker.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = debit, name = "Kasa", kind = "Asset", reasonCode = "ACC" });
        await maker.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = credit, name = "Satış", kind = "Income", reasonCode = "ACC" });
        object Journal(Guid id) => new
        {
            journalId = id, entryDate = new DateOnly(2034, 5, 10), description = "Test", reasonCode = "ACC",
            lines = new object[]
            {
                new { accountCode = debit, currency = "TRY", side = "Debit", amount = 10m, memo = (string?)null },
                new { accountCode = credit, currency = "TRY", side = "Credit", amount = 10m, memo = (string?)null },
            },
        };

        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/journals", Journal(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2034/5/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);
        Assert.NotEqual(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/journals", Journal(Guid.NewGuid()))).StatusCode);

        var requestId = Guid.NewGuid();
        var request = await maker.PostAsJsonAsync("/api/v1/accounting/periods/2034/5/reopen-requests", new { requestId, reasonCode = "AUDIT_FIX" });
        Assert.Equal(HttpStatusCode.Created, request.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/accounting/period-reopenings/{requestId}/decision", new { approve = true, reasonCode = "AUDIT_FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2034/5/reopen-requests", new { requestId = Guid.NewGuid(), reasonCode = "AUDIT_FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await checker.PostAsJsonAsync($"/api/v1/accounting/period-reopenings/{Guid.NewGuid()}/decision", new { approve = true, reasonCode = "AUDIT_FIX" })).StatusCode);

        // Karar bekleyen talep dönemi açmaz.
        Assert.NotEqual(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/journals", Journal(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/accounting/period-reopenings/{requestId}/decision", new { approve = true, reasonCode = "AUDIT_FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/journals", Journal(Guid.NewGuid()))).StatusCode);

        var list = (await maker.GetFromJsonAsync<ReopeningPage>("/api/v1/accounting/period-reopenings?status=Approved"))!;
        Assert.Contains(list.Items, i => i.Id == requestId && i is { Year: 2034, Month: 5, ReasonCode: "AUDIT_FIX" });

        await using var connection = await Open();
        var tenant = ApiFactory.Tenant.Value;
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.period_locks WHERE tenant_id = '{tenant}' AND year = 2034 AND month = 5"));
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.period_reopenings WHERE tenant_id = '{tenant}' AND id = '{requestId}' AND status = 'Approved' AND decided_by <> actor_id"));
        await AssertRejected(connection, $"DELETE FROM accounting.period_reopenings WHERE id = '{requestId}'");
        await AssertRejected(connection, $"UPDATE accounting.period_reopenings SET year = 2035 WHERE id = '{requestId}'");
        await AssertRejected(connection, $"UPDATE accounting.period_reopenings SET status = 'Rejected' WHERE id = '{requestId}'");
        await AssertRejected(connection, $"DELETE FROM accounting.period_locks WHERE year = 2034 AND month = 5");

        // Açık dönem raporu canlı okur: yeni kayıt mizanda görünür.
        var trial = await maker.GetStringAsync("/api/v1/accounting/reports/trial-balance?from=2034-05-01&to=2034-05-31");
        Assert.Contains(debit, trial, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejected_reopening_leaves_the_period_closed_and_check_constraints_hold()
    {
        var maker = await Staff();
        var checker = await Staff();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2035/3/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);
        var requestId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2035/3/reopen-requests", new { requestId, reasonCode = "AUDIT_FIX" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/accounting/period-reopenings/{requestId}/decision", new { approve = false, reasonCode = "NOT_NEEDED" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await checker.PostAsJsonAsync($"/api/v1/accounting/period-reopenings/{requestId}/decision", new { approve = true, reasonCode = "NOT_NEEDED" })).StatusCode);

        await using var connection = await Open();
        await AssertRejected(connection, $"INSERT INTO accounting.period_reopenings (tenant_id, id, year, month, requested_at, status, actor_id, terminal, reason_code, correlation_id) VALUES ('{ApiFactory.Tenant.Value}', gen_random_uuid(), 2036, 1, now(), 'Pending', gen_random_uuid(), 'T', 'X', gen_random_uuid())"); // kilitsiz dönem (FK)
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.period_reopenings WHERE tenant_id = '{ApiFactory.Tenant.Value}' AND id = '{requestId}' AND status = 'Rejected'"));
    }

    [Fact]
    public async Task Reopened_period_is_closed_again_with_a_fresh_balance_generation_and_reports_use_it()
    {
        var maker = await Staff();
        var checker = await Staff();
        var (cash, revenue) = (Code(), Code());
        await maker.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = cash, name = "Kasa", kind = "Asset", reasonCode = "ACC" });
        await maker.PostAsJsonAsync("/api/v1/accounting/accounts", new { code = revenue, name = "Satış", kind = "Income", reasonCode = "ACC" });
        Task<HttpResponseMessage> Post(DateOnly date, decimal amount) => maker.PostAsJsonAsync("/api/v1/accounting/journals", new
        {
            journalId = Guid.NewGuid(), entryDate = date, description = "Test", reasonCode = "ACC",
            lines = new object[]
            {
                new { accountCode = cash, currency = "TRY", side = "Debit", amount, memo = (string?)null },
                new { accountCode = revenue, currency = "TRY", side = "Credit", amount, memo = (string?)null },
            },
        });

        Assert.Equal(HttpStatusCode.Created, (await Post(new DateOnly(2037, 4, 10), 100m)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(new DateOnly(2037, 5, 10), 5m)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);
        const string report = "/api/v1/accounting/reports/trial-balance?from=2037-05-01&to=2037-05-31";
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);

        var reopen = Guid.NewGuid();
        await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/reopen-requests", new { requestId = reopen, reasonCode = "AUDIT_FIX" });
        await checker.PostAsJsonAsync($"/api/v1/accounting/period-reopenings/{reopen}/decision", new { approve = true, reasonCode = "AUDIT_FIX" });
        Assert.Equal(HttpStatusCode.Created, (await Post(new DateOnly(2037, 4, 20), 50m)).StatusCode);

        var reclose = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/close", new { requestId = reclose, reasonCode = "MONTH_END" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/close", new { requestId = reclose, reasonCode = "MONTH_END" })).StatusCode);
        Assert.NotEqual(HttpStatusCode.Created, (await Post(new DateOnly(2037, 4, 25), 1m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/close", new { requestId = Guid.NewGuid(), reasonCode = "MONTH_END" })).StatusCode);

        await using var connection = await Open();
        var tenant = ApiFactory.Tenant.Value;
        // İlk nesil 100, yeni nesil 150: raporlar (Mayıs açılışı) en son nesli okur.
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM accounting.period_reclosures WHERE tenant_id = '{tenant}' AND id = '{reclose}' AND generation = 1"));
        Assert.Equal(100L, await Scalar(connection, $"SELECT amount FROM accounting.period_balances WHERE tenant_id = '{tenant}' AND year = 2037 AND month = 4 AND generation = 0 AND account_code = '{cash}'"));
        Assert.Equal(150L, await Scalar(connection, $"SELECT amount FROM accounting.period_balances WHERE tenant_id = '{tenant}' AND year = 2037 AND month = 4 AND generation = 1 AND account_code = '{cash}'"));
        var trial = await maker.GetFromJsonAsync<Sgt.Modules.Accounting.Application.Reports.TrialBalance>(report);
        Assert.Equal(150m, trial!.Lines.Single(l => l.AccountCode == cash).Opening);

        await AssertRejected(connection, $"DELETE FROM accounting.period_reclosures WHERE id = '{reclose}'");
        await AssertRejected(connection, $"UPDATE accounting.period_balances SET amount = 1 WHERE account_code = '{cash}'");
        // Sahte nesil özeti ayrı işlemde yazılamaz.
        await AssertRejected(connection, $"INSERT INTO accounting.period_balances (tenant_id, year, month, generation, account_code, currency, amount, try_amount) VALUES ('{tenant}', 2037, 4, 2, '{revenue}', 'TRY', 1, 1)");
        // Aynı açmayı ikinci kez kapatan kayıt (sıradaki olmayan nesil) reddedilir.
        await AssertRejected(connection, $"INSERT INTO accounting.period_reclosures (tenant_id, id, year, month, reopening_id, generation, closed_at, actor_id, terminal, reason_code, correlation_id) VALUES ('{tenant}', gen_random_uuid(), 2037, 4, '{reopen}', 2, now(), gen_random_uuid(), 'T', 'X', gen_random_uuid())");

        // İkinci tur: yeniden açma mümkün (tek bekleyen kuralı yalnız Pending).
        var again = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/accounting/periods/2037/4/reopen-requests", new { requestId = again, reasonCode = "AUDIT_FIX" })).StatusCode);
    }
}
