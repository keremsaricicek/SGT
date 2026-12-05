using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.Modules.Assistant.Infrastructure.Persistence;

namespace Sgt.Api.Tests;

/// <summary>Veri denetimi (Assistant 048-050): kurallar veritabanında da korunur; gerçek PostgreSQL.</summary>
public sealed class AssistantDataIntegrityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task AssertRejected(string sql) => await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));

    private static string ToolCall(Guid tenant, Guid id) =>
        $"INSERT INTO assistant.tool_calls (tenant_id, id, user_id, terminal, reason_code, correlation_id, tool, outcome, arguments_digest, at) " +
        $"VALUES ('{tenant}', '{id}', gen_random_uuid(), 'T', 'R', gen_random_uuid(), 'live_floor', 'Succeeded', 'abc', now())";

    private static string Stay(Guid tenant, Guid id, Guid requester, string checkIn = "2026-12-20", string checkOut = "2026-12-22", int guests = 2) =>
        $"INSERT INTO assistant.stay_requests (tenant_id, id, player_id, check_in, check_out, guests, note, via_assistant, requested_by, request_terminal, request_reason_code, request_correlation_id, requested_at, status) " +
        $"VALUES ('{tenant}', '{id}', gen_random_uuid(), '{checkIn}', '{checkOut}', {guests}, 'n', false, '{requester}', 'T', 'R', gen_random_uuid(), now(), 'Pending')";

    [Fact]
    public async Task Tool_call_log_is_append_only()
    {
        var (tenant, id) = (Guid.NewGuid(), Guid.NewGuid());
        await Execute(ToolCall(tenant, id));

        await AssertRejected($"UPDATE assistant.tool_calls SET outcome = 'Denied' WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"DELETE FROM assistant.tool_calls WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected(ToolCall(tenant, Guid.NewGuid()).Replace("'Succeeded'", "'Bogus'", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("2026-12-22", "2026-12-20", 2)]
    [InlineData("2026-12-20", "2026-12-20", 2)]
    [InlineData("2026-12-20", "2027-02-01", 2)]
    [InlineData("2026-12-20", "2026-12-22", 0)]
    [InlineData("2026-12-20", "2026-12-22", 11)]
    public async Task Stay_request_check_constraints_reject_invalid_rows(string checkIn, string checkOut, int guests)
    {
        await AssertRejected(Stay(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), checkIn, checkOut, guests));
    }

    [Fact]
    public async Task Stay_request_four_eyes_decision_fields_and_immutability()
    {
        var (tenant, id, maker) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Execute(Stay(tenant, id, maker));
        var decide = (Guid by, string status) =>
            $"UPDATE assistant.stay_requests SET status = '{status}', decided_by = '{by}', decided_at = now(), decision_terminal = 'T', decision_reason_code = 'R', decision_correlation_id = gen_random_uuid() " +
            $"WHERE tenant_id = '{tenant}' AND id = '{id}'";

        await AssertRejected(decide(maker, "Approved"));
        await AssertRejected($"UPDATE assistant.stay_requests SET status = 'Approved' WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"UPDATE assistant.stay_requests SET guests = 5, status = 'Approved' WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await Execute(decide(Guid.NewGuid(), "Approved"));

        await AssertRejected($"UPDATE assistant.stay_requests SET guests = 9 WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"UPDATE assistant.stay_requests SET status = 'Rejected' WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"DELETE FROM assistant.stay_requests WHERE tenant_id = '{tenant}' AND id = '{id}'");
    }

    [Fact]
    public async Task Work_item_is_unique_per_source_completes_once_and_cannot_be_deleted()
    {
        var (tenant, id, source) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        string Insert(Guid itemId) =>
            $"INSERT INTO assistant.work_items (tenant_id, id, kind, source_id, player_id, check_in, check_out, created_at, status) " +
            $"VALUES ('{tenant}', '{itemId}', 'StayArrangement', '{source}', gen_random_uuid(), '2026-12-20', '2026-12-22', now(), 'Open')";
        await Execute(Insert(id));

        await AssertRejected(Insert(Guid.NewGuid()));
        await AssertRejected($"UPDATE assistant.work_items SET status = 'Done' WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await Execute($"UPDATE assistant.work_items SET status = 'Done', completed_by = gen_random_uuid(), completed_at = now() WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"UPDATE assistant.work_items SET player_id = gen_random_uuid() WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"DELETE FROM assistant.work_items WHERE tenant_id = '{tenant}' AND id = '{id}'");
    }

    [Fact]
    public async Task Proposal_fields_are_frozen_and_only_leave_pending_once()
    {
        var (tenant, id) = (Guid.NewGuid(), Guid.NewGuid());
        await Execute(
            "INSERT INTO assistant.action_proposals (tenant_id, id, session_id, kind, parameters_encrypted, proposer, created_at, expires_at, status) " +
            $"VALUES ('{tenant}', '{id}', gen_random_uuid(), 'stay_request.create', 'x', gen_random_uuid(), now(), now() + interval '10 minutes', 'Pending')");

        await AssertRejected($"UPDATE assistant.action_proposals SET kind = 'stay_request.create', proposer = gen_random_uuid(), status = 'Confirmed', resolved_at = now() WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await Execute($"UPDATE assistant.action_proposals SET status = 'Confirmed', resolved_at = now() WHERE tenant_id = '{tenant}' AND id = '{id}'");
        await AssertRejected($"UPDATE assistant.action_proposals SET status = 'Cancelled', resolved_at = now() WHERE tenant_id = '{tenant}' AND id = '{id}'");
    }

    [Fact]
    public async Task Session_delete_cascades_to_messages_but_messages_cannot_be_edited()
    {
        var (tenant, session) = (Guid.NewGuid(), Guid.NewGuid());
        await Execute($"INSERT INTO assistant.sessions (tenant_id, id, user_id, started_at, last_activity_at) VALUES ('{tenant}', '{session}', gen_random_uuid(), now(), now())");
        await Execute($"INSERT INTO assistant.session_messages (tenant_id, session_id, seq, role, content_encrypted, at) VALUES ('{tenant}', '{session}', 0, 'User', 'x', now())");

        await AssertRejected($"UPDATE assistant.session_messages SET content_encrypted = 'y' WHERE session_id = '{session}'");
        await AssertRejected($"INSERT INTO assistant.session_messages (tenant_id, session_id, seq, role, content_encrypted, at) VALUES ('{tenant}', '{session}', 0, 'User', 'x', now())");
        await AssertRejected($"INSERT INTO assistant.session_messages (tenant_id, session_id, seq, role, content_encrypted, at) VALUES ('{tenant}', '{session}', 1, 'Root', 'x', now())");
        await Execute($"DELETE FROM assistant.sessions WHERE id = '{session}'");
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var count = new NpgsqlCommand($"SELECT count(*) FROM assistant.session_messages WHERE session_id = '{session}'", connection);
        Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Assistant_migration_rolls_back_and_forward()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AssistantDbContext>();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync("0");
        Assert.False(await TableExists("assistant.stay_requests"));
        await migrator.MigrateAsync();
        Assert.True(await TableExists("assistant.stay_requests"));
    }

    private async Task<bool> TableExists(string name)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT to_regclass('{name}') IS NOT NULL", connection);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
}
