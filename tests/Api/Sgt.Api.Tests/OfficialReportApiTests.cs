using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Spec 081: resmi rapor ayarı (dört göz, varsayılan kapalı), eşik üstü nakit bildirimi ve resmi nakit raporu; Finance sorgusu gerçek PostgreSQL'de.</summary>
public sealed class OfficialReportApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static string Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessCalendar.TimeZone).DateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string Yesterday => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessCalendar.TimeZone).DateTime).AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private async Task Seed(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SET session_replication_role = replica; " + string.Join('\n', statements), connection);
        await command.ExecuteNonQueryAsync();
    }

    private static string Tx(Guid tenant, Guid player, string kind, string instrument, string currency, decimal amount, string status, string decidedSql) =>
        $"INSERT INTO finance.player_account_transactions (id, tenant_id, player_id, kind, instrument, currency, amount, shift_id, requested_at, requested_by, terminal, reason_code, correlation_id, second_approval_required, status, decided_by, decided_at) " +
        $"VALUES (gen_random_uuid(), '{tenant}', '{player}', '{kind}', '{instrument}', '{currency}', {amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}, gen_random_uuid(), now(), gen_random_uuid(), 'T', 'R', gen_random_uuid(), false, '{status}', {(status == "Pending" ? "NULL" : "gen_random_uuid()")}, {decidedSql});";

    [Fact]
    public async Task Finance_cash_query_filters_by_threshold_instrument_status_tenant_and_local_day()
    {
        var tenant = Guid.NewGuid();
        var other = Guid.NewGuid();
        var player = Guid.NewGuid();
        // KKTC kış saati UTC+2: 10 Kasım yerel günü = [09 Kasım 22:00Z, 10 Kasım 22:00Z)
        var from = new DateTimeOffset(2026, 11, 9, 22, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 11, 11, 22, 0, 0, TimeSpan.Zero);
        string At(int day, int hour, int minute = 0) => $"'2026-11-{day:00}T{hour:00}:{minute:00}:00Z'";
        await Seed(
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 1000m, "Approved", At(10, 10)),      // eşikte: dahil
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 999.99m, "Approved", At(10, 11)),    // eşik altı
            Tx(tenant, player, "CashOut", "Cash", "EUR", 600m, "Approved", At(10, 22, 30)), // yerel 11 Kasım 00:30, EUR eşik 500
            Tx(tenant, player, "BuyIn", "Chips", "TRY", 5000m, "Approved", At(10, 12)),     // nakit değil
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 5000m, "Rejected", At(10, 12)),       // onaysız
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 5000m, "Pending", "NULL"),
            Tx(tenant, player, "MarkerIssue", "Cash", "TRY", 5000m, "Approved", At(10, 13)), // kind dışı
            Tx(tenant, player, "BuyIn", "Cash", "GBP", 9000m, "Approved", At(10, 13)),       // GBP eşiği yok
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 5000m, "Approved", At(12, 10)),       // aralık dışı
            Tx(other, player, "BuyIn", "Cash", "TRY", 7000m, "Approved", At(10, 10)));       // başka kiracı

        await using var scope = api.Services.CreateAsyncScope();
        var query = scope.ServiceProvider.GetRequiredService<ICashTransactionQuery>();
        var rows = await query.AtOrAbove(new TenantId(tenant), from, to, [new CashThreshold("TRY", 1000m), new CashThreshold("EUR", 500m)], 100, default);
        Assert.Equal([(true, "TRY", 1000m), (false, "EUR", 600m)], rows.Select(r => (r.IsCashIn, r.Currency, r.Amount)));
        Assert.Single(await query.AtOrAbove(new TenantId(tenant), from, to, [new CashThreshold("TRY", 1000m), new CashThreshold("EUR", 500m)], 1, default));
        Assert.Empty(await query.AtOrAbove(new TenantId(tenant), from, to, [], 100, default));

        var totals = await query.DailyTotals(new TenantId(tenant), from, to, default);
        var tryDay10 = Assert.Single(totals, t => t.Day == new DateOnly(2026, 11, 10) && t.Currency == "TRY");
        Assert.Equal((1999.99m, 0m, 2), (tryDay10.CashIn, tryDay10.CashOut, tryDay10.Transactions));
        var eurDay11 = Assert.Single(totals, t => t.Day == new DateOnly(2026, 11, 11) && t.Currency == "EUR");
        Assert.Equal((0m, 600m), (eurDay11.CashIn, eurDay11.CashOut));
        Assert.DoesNotContain(totals, t => t.Day == new DateOnly(2026, 11, 12));
    }

    [Fact]
    public async Task Settings_default_off_four_eyes_idempotency_validation_and_reports()
    {
        var proposer = await UserWith("report.official_settings:propose", "report.official:view");
        var approver = await UserWith("report.official_settings:approve", "report.official:view", "approvals.inbox:view");
        var nobody = await UserWith("cage.tito:view");
        var tenant = ApiFactory.Tenant.Value;
        var player = Guid.NewGuid();
        string Recent(int minutesAgo) => $"now() - interval '{minutesAgo} minutes'";
        await Seed(
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 12_000m, "Approved", Recent(10)),
            Tx(tenant, player, "BuyIn", "Cash", "TRY", 3_000m, "Approved", Recent(9)),
            Tx(tenant, player, "CashOut", "Cash", "TRY", 20_000m, "Approved", Recent(8)));

        var disabled = await proposer.GetFromJsonAsync<JsonObject>($"/api/v1/reports/cash-threshold?from={Yesterday}&to={Today}");
        Assert.Empty(disabled!["rows"]!.AsArray());
        Assert.Empty((await proposer.GetFromJsonAsync<JsonObject>($"/api/v1/reports/official-cash?from={Yesterday}&to={Today}"))!["rows"]!.AsArray());
        var current = await proposer.GetFromJsonAsync<JsonObject>("/api/v1/reports/official-settings");
        Assert.False((bool)current!["enabled"]!);

        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync("/api/v1/reports/official-settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", new { requestId = Guid.NewGuid(), enabled = true, reasonCode = "OFFICIAL" })).StatusCode);

        foreach (var bad in new object[]
        {
            new { requestId = Guid.NewGuid(), enabled = true, thresholds = new Dictionary<string, decimal?> { ["TRY"] = -1m }, reasonCode = "OFFICIAL" },
            new { requestId = Guid.NewGuid(), enabled = true, thresholds = new Dictionary<string, decimal?> { ["TRY"] = 10.123m }, reasonCode = "OFFICIAL" },
            new { requestId = Guid.NewGuid(), enabled = true, thresholds = new Dictionary<string, decimal?> { ["JPY"] = 10m }, reasonCode = "OFFICIAL" },
            new { requestId = Guid.NewGuid(), enabled = true, taxPercent = 100.01m, reasonCode = "OFFICIAL" },
            new { requestId = Guid.NewGuid(), enabled = true, taxNumber = new string('1', 31), reasonCode = "OFFICIAL" },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await proposer.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", bad)).StatusCode);
        }

        var id = Guid.NewGuid();
        var body = new { requestId = id, enabled = true, thresholds = new Dictionary<string, decimal?> { ["TRY"] = 10_000m, ["EUR"] = null }, taxPercent = 5.5m, taxNumber = "TR-123", reasonCode = "OFFICIAL" };
        Assert.Equal(HttpStatusCode.Created, (await proposer.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await proposer.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await proposer.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", new { requestId = id, enabled = false, reasonCode = "OFFICIAL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await proposer.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", new { requestId = Guid.NewGuid(), enabled = true, reasonCode = "OFFICIAL" })).StatusCode); // tek bekleyen

        var inbox = await approver.GetFromJsonAsync<JsonObject>("/api/v1/approvals/pending?limit=100");
        Assert.Contains(inbox!["items"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == id && (string)i["approvePermission"]! == "report.official_settings:approve");

        var both = await UserWith("report.official_settings:propose", "report.official_settings:approve");
        Assert.Equal(HttpStatusCode.Forbidden, (await proposer.PostAsJsonAsync($"/api/v1/reports/official-settings/proposals/{id}/decision", new { approve = true, reasonCode = "OFFICIAL" })).StatusCode); // izin yok
        Assert.NotNull(both);
        var approvers = new List<HttpClient> { approver };
        for (var i = 0; i < 3; i++)
        {
            approvers.Add(await UserWith("report.official_settings:approve"));
        }

        var results = await Task.WhenAll(approvers.Select(a => a.PostAsJsonAsync($"/api/v1/reports/official-settings/proposals/{id}/decision", new { approve = true, reasonCode = "OFFICIAL" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));

        var active = await proposer.GetFromJsonAsync<JsonObject>("/api/v1/reports/official-settings");
        Assert.True((bool)active!["enabled"]!);
        Assert.Equal(10_000m, active["thresholds"]!["TRY"]!.GetValue<decimal>());
        Assert.Equal(5.5m, active["taxPercent"]!.GetValue<decimal>());

        var report = await proposer.GetFromJsonAsync<JsonObject>($"/api/v1/reports/cash-threshold?from={Yesterday}&to={Today}");
        var rows = report!["rows"]!.AsArray().Select(r => r!.AsArray().Select(c => (string)c!).ToArray()).ToList();
        Assert.Equal(2, rows.Count); // 12.000 giriş ve 20.000 çıkış; 3.000 eşik altı
        Assert.Contains(rows, r => r[2] == "Giriş" && r[4] == "12000.00" && r[5] == "10000.00");
        Assert.Contains(rows, r => r[2] == "Çıkış" && r[4] == "20000.00");

        var official = await proposer.GetFromJsonAsync<JsonObject>($"/api/v1/reports/official-cash?from={Yesterday}&to={Today}");
        var day = official!["rows"]!.AsArray().Select(r => r!.AsArray().Select(c => (string)c!).ToArray()).Single(r => r[1] == "TRY");
        Assert.Equal(["15000.00", "20000.00", "3", "2", "15000.00", "825.00"], day[2..]);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        foreach (var sql in new[] { "UPDATE reporting.official_settings_proposals SET tax_percent = 1", "DELETE FROM reporting.official_settings_proposals" })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        }
    }

    [Fact]
    public async Task Requester_cannot_approve_own_settings_proposal_and_rejection_leaves_defaults()
    {
        var both = await UserWith("report.official_settings:propose", "report.official_settings:approve");
        var other = await UserWith("report.official_settings:approve");
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await both.PostAsJsonAsync("/api/v1/reports/official-settings/proposals", new { requestId = id, enabled = true, taxPercent = 1m, reasonCode = "OFFICIAL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await both.PostAsJsonAsync($"/api/v1/reports/official-settings/proposals/{id}/decision", new { approve = true, reasonCode = "OFFICIAL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsJsonAsync($"/api/v1/reports/official-settings/proposals/{id}/decision", new { approve = false, reasonCode = "OFFICIAL" })).StatusCode);
        var list = await both.GetFromJsonAsync<JsonObject>("/api/v1/reports/official-settings/proposals?status=Rejected");
        Assert.Contains(list!["items"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == id);
        Assert.Equal(HttpStatusCode.BadRequest, (await both.GetAsync("/api/v1/reports/official-settings/proposals?status=Nope")).StatusCode);
    }
}
