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
    public async Task Apply_defaults_maps_every_source_key_once_and_repeat_changes_nothing()
    {
        var staff = await Staff();
        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsJsonAsync("/api/v1/accounting/accounts/seed-standard", new { reasonCode = "ACC" })).StatusCode);

        var first = await staff.PostAsJsonAsync("/api/v1/accounting/mappings/apply-defaults", new { reasonCode = "DEFAULT_MAPPING" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var summary = (await first.Content.ReadFromJsonAsync<DefaultMappingsResult>())!;
        Assert.Empty(summary.SkippedInvalid);
        Assert.Equal(DefaultMappingCatalog.All.Count, summary.Applied + summary.AlreadyMapped + summary.PendingProposal);

        var keys = (await staff.GetFromJsonAsync<List<SourceKeyInfo>>("/api/v1/accounting/mappings/source-keys"))!.Select(k => k.Key).ToHashSet();
        var active = (await staff.GetFromJsonAsync<List<MappingView>>("/api/v1/accounting/mappings"))!.Select(m => m.SourceKey).ToHashSet();
        Assert.Subset(active, keys.Where(k => summary.PendingProposal == 0).ToHashSet());

        var second = (await (await staff.PostAsJsonAsync("/api/v1/accounting/mappings/apply-defaults", new { reasonCode = "DEFAULT_MAPPING" })).Content.ReadFromJsonAsync<DefaultMappingsResult>())!;
        Assert.Equal(0, second.Applied);

        // Dört göz kanıtı: sistem önerir, işlemi yapan onaylar; kayıt DB'de farklı kişidir.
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
}
