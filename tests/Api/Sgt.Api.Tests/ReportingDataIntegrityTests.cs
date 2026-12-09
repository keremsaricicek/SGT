using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>Veri denetimi (Reporting 030): hedef önerisi kuralları veritabanında da korunur; gerçek PostgreSQL.</summary>
public sealed class ReportingDataIntegrityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static string Insert(Guid tenant, Guid id, string period, string kind, string currency, string amount, Guid maker, string status) =>
        $@"INSERT INTO reporting.target_proposals
        (tenant_id, id, period, kind, currency, amount, note, requested_by, request_terminal, request_reason_code, request_correlation_id, requested_at, status)
        VALUES ('{tenant}', '{id}', '{period}', '{kind}', '{currency}', {amount}, 'n', '{maker}', 'T', 'R', gen_random_uuid(), now(), '{status}')";

    [Theory]
    [InlineData("Weekly", "WinTarget", "TRY", "10", "Bogus")]
    [InlineData("Weekly", "WinTarget", "TRY", "0", "Pending")]
    [InlineData("Weekly", "WinTarget", "TRY", "-1", "Pending")]
    [InlineData("Weekly", "WinTarget", "JPY", "10", "Pending")]
    [InlineData("Yearly", "WinTarget", "TRY", "10", "Pending")]
    [InlineData("Weekly", "Other", "TRY", "10", "Pending")]
    public async Task Check_constraints_reject_invalid_rows(string period, string kind, string currency, string amount, string status)
    {
        await AssertRejected(Insert(Guid.NewGuid(), Guid.NewGuid(), period, kind, currency, amount, Guid.NewGuid(), status));
    }

    [Fact]
    public async Task Decided_by_must_differ_from_requested_by_and_decision_fields_must_match_status()
    {
        var (tenant, id, maker) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Execute(Row(tenant, id, "Daily", "WinTarget", "TRY", maker));

        await AssertRejected(Decide(tenant, id, "Approved", maker));
        await AssertRejected($"UPDATE reporting.target_proposals SET status = 'Approved' WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await Execute(Decide(tenant, id, "Approved", Guid.NewGuid()));
    }

    [Fact]
    public async Task Decided_proposal_and_its_request_fields_cannot_be_changed_or_deleted()
    {
        var (tenant, id, maker) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Execute(Row(tenant, id, "Daily", "WinTarget", "TRY", maker));
        var where = $"WHERE tenant_id = '{tenant}' AND id = '{id}'";
        await AssertRejected($"UPDATE reporting.target_proposals SET amount = 99 {where}");
        await Execute(Decide(tenant, id, "Approved", Guid.NewGuid()));

        await AssertRejected($"UPDATE reporting.target_proposals SET amount = 99 {where}");
        await AssertRejected($"UPDATE reporting.target_proposals SET status = 'Rejected' {where}");
        await AssertRejected($"UPDATE reporting.target_proposals SET decided_by = gen_random_uuid() {where}");
        await AssertRejected($"DELETE FROM reporting.target_proposals {where}");
    }

    [Fact]
    public async Task Only_one_pending_proposal_per_tenant_period_kind_and_currency()
    {
        var (tenant, maker) = (Guid.NewGuid(), Guid.NewGuid());
        await Execute(Row(tenant, Guid.NewGuid(), "Daily", "WinTarget", "TRY", maker));
        await AssertRejected(Row(tenant, Guid.NewGuid(), "Daily", "WinTarget", "TRY", maker));
        await Execute(Row(tenant, Guid.NewGuid(), "Daily", "WinTarget", "EUR", maker));
        await Execute(Row(Guid.NewGuid(), Guid.NewGuid(), "Daily", "WinTarget", "TRY", maker));
    }

    [Fact]
    public async Task Second_pending_proposal_for_same_key_is_409_and_huge_amount_is_400()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var maker = UserId.New();
        await api.AddUser(maker);
        await TestRoles.GrantTo(admin, maker, "report.targets:propose");
        var client = api.ClientFor(maker);
        client.DefaultRequestHeaders.Add("X-Terminal", "TV-1");

        var huge = await client.PostAsJsonAsync("/api/v1/reports/targets/proposals", new { requestId = Guid.NewGuid(), period = "Weekly", kind = "LossBudget", currency = "USD", amount = 1_000_000_000_000m, note = "x", reasonCode = "TARGET" });
        var first = await client.PostAsJsonAsync("/api/v1/reports/targets/proposals", new { requestId = Guid.NewGuid(), period = "Weekly", kind = "LossBudget", currency = "USD", amount = 5m, note = "x", reasonCode = "TARGET" });
        var second = await client.PostAsJsonAsync("/api/v1/reports/targets/proposals", new { requestId = Guid.NewGuid(), period = "Weekly", kind = "LossBudget", currency = "USD", amount = 6m, note = "x", reasonCode = "TARGET" });

        Assert.Equal(HttpStatusCode.BadRequest, huge.StatusCode);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    private static string Row(Guid tenant, Guid id, string period, string kind, string currency, Guid maker) =>
        Insert(tenant, id, period, kind, currency, "10", maker, "Pending");

    private static string Decide(Guid tenant, Guid id, string status, Guid by) =>
        $@"UPDATE reporting.target_proposals SET status = '{status}', decided_by = '{by}', decided_at = now(), decision_terminal = 'T', decision_reason_code = 'R', decision_correlation_id = gen_random_uuid()
           WHERE tenant_id = '{tenant}' AND id = '{id}'";

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task AssertRejected(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
