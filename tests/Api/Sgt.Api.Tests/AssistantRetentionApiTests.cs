using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>Spec 054 KK3 + KK4: belge imha/maskeleme işi (karar verilmiş konaklama notu 24 ay, araç çağrısı özeti 13 ay); gerçek PostgreSQL.</summary>
public sealed class AssistantRetentionApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly Guid Tenant = ApiFactory.Tenant.Value;

    private async Task<object?> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private async Task Execute(string sql) => await Scalar(sql);

    private static string Stay(Guid id, string status, string decidedAt, string note = "Kişisel not") =>
        $"INSERT INTO assistant.stay_requests (tenant_id, id, player_id, check_in, check_out, guests, note, via_assistant, requested_by, request_terminal, request_reason_code, request_correlation_id, requested_at, status" +
        (status == "Pending" ? ")" : ", decided_by, decided_at, decision_terminal, decision_reason_code, decision_correlation_id)") +
        $" VALUES ('{Tenant}', '{id}', gen_random_uuid(), '2026-12-20', '2026-12-22', 2, '{note}', false, gen_random_uuid(), 'T', 'R', gen_random_uuid(), now() - interval '40 months', '{status}'" +
        (status == "Pending" ? ")" : $", gen_random_uuid(), {decidedAt}, 'T', 'R', gen_random_uuid())");

    private static string ToolCall(Guid id, string at) =>
        $"INSERT INTO assistant.tool_calls (tenant_id, id, user_id, terminal, reason_code, correlation_id, tool, outcome, arguments_digest, at) " +
        $"VALUES ('{Tenant}', '{id}', gen_random_uuid(), 'T', 'R', gen_random_uuid(), 'live_floor', 'Succeeded', '{new string('a', 64)}', {at})";

    private async Task AssertRejected(string sql) => await Assert.ThrowsAsync<PostgresException>(() => Execute(sql));

    [Fact]
    public async Task Retention_job_masks_expired_decided_notes_and_tool_call_digests_in_batches_idempotently_and_never_deletes()
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, "assistant.history:destroy");
        var client = api.ClientFor(user);
        var (oldDecided, freshDecided, pending, oldCall, freshCall) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Execute(Stay(oldDecided, "Approved", "now() - interval '30 months'"));
        await Execute(Stay(freshDecided, "Rejected", "now() - interval '2 months'"));
        await Execute(Stay(pending, "Pending", "NULL"));
        await Execute(ToolCall(oldCall, "now() - interval '14 months'"));
        await Execute(ToolCall(freshCall, "now() - interval '1 month'"));

        var noReason = await client.PostAsJsonAsync("/api/v1/assistant/retention/run", new { reasonCode = "" });
        var run = await client.PostAsJsonAsync("/api/v1/assistant/retention/run", new { reasonCode = "RETENTION" });
        var first = (await run.Content.ReadFromJsonAsync<Result>())!;
        var again = (await (await client.PostAsJsonAsync("/api/v1/assistant/retention/run", new { reasonCode = "RETENTION" })).Content.ReadFromJsonAsync<Result>())!;

        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);
        Assert.True(first.StayNotesMasked >= 1 && first.ToolCallsMasked >= 1);
        Assert.Equal(0, again.StayNotesMasked);
        Assert.Equal(0, again.ToolCallsMasked);
        Assert.Equal(1L, await Scalar($"SELECT count(*) FROM assistant.stay_requests WHERE id = '{oldDecided}' AND note = '[anonim]' AND note_masked_at IS NOT NULL AND status = 'Approved' AND guests = 2"));
        Assert.Equal(1L, await Scalar($"SELECT count(*) FROM assistant.stay_requests WHERE id = '{freshDecided}' AND note = 'Kişisel not' AND note_masked_at IS NULL"));
        Assert.Equal(1L, await Scalar($"SELECT count(*) FROM assistant.stay_requests WHERE id = '{pending}' AND note = 'Kişisel not'"));
        Assert.Equal(1L, await Scalar($"SELECT count(*) FROM assistant.tool_calls WHERE id = '{oldCall}' AND arguments_digest = repeat('0', 64) AND arguments_masked_at IS NOT NULL AND tool = 'live_floor' AND outcome = 'Succeeded'"));
        Assert.Equal(1L, await Scalar($"SELECT count(*) FROM assistant.tool_calls WHERE id = '{freshCall}' AND arguments_digest = repeat('a', 64)"));
    }

    [Fact]
    public async Task Update_guard_is_limited_to_the_retention_fields()
    {
        var (decided, pending, call) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Execute(Stay(decided, "Approved", "now() - interval '30 months'"));
        await Execute(Stay(pending, "Pending", "NULL"));
        await Execute(ToolCall(call, "now() - interval '14 months'"));

        // Bekleyen talep maskelenemez; başka alan maskeyle birlikte değişemez; yanlış değerle maskelenemez; silinemez.
        await AssertRejected($"UPDATE assistant.stay_requests SET note = '[anonim]', note_masked_at = now() WHERE id = '{pending}'");
        await AssertRejected($"UPDATE assistant.stay_requests SET note = '[anonim]', note_masked_at = now(), guests = 5 WHERE id = '{decided}'");
        await AssertRejected($"UPDATE assistant.stay_requests SET note = 'başka', note_masked_at = now() WHERE id = '{decided}'");
        await AssertRejected($"UPDATE assistant.stay_requests SET note = 'elle' WHERE id = '{decided}'");
        await AssertRejected($"UPDATE assistant.tool_calls SET outcome = 'Denied', arguments_digest = repeat('0', 64), arguments_masked_at = now() WHERE id = '{call}'");
        await AssertRejected($"UPDATE assistant.tool_calls SET arguments_digest = 'abc', arguments_masked_at = now() WHERE id = '{call}'");
        await AssertRejected($"UPDATE assistant.tool_calls SET outcome = 'Denied' WHERE id = '{call}'");
        await AssertRejected($"DELETE FROM assistant.tool_calls WHERE id = '{call}'");
        await AssertRejected($"DELETE FROM assistant.stay_requests WHERE id = '{decided}'");

        // Doğru maskeleme bir kez olur, geri alınamaz.
        await Execute($"UPDATE assistant.stay_requests SET note = '[anonim]', note_masked_at = now() WHERE id = '{decided}'");
        await AssertRejected($"UPDATE assistant.stay_requests SET note = 'geri', note_masked_at = NULL WHERE id = '{decided}'");
        await Execute($"UPDATE assistant.tool_calls SET arguments_digest = repeat('0', 64), arguments_masked_at = now() WHERE id = '{call}'");
        await AssertRejected($"UPDATE assistant.tool_calls SET arguments_digest = repeat('1', 64), arguments_masked_at = now() WHERE id = '{call}'");
    }

    private sealed record Result(int StayNotesMasked, int ToolCallsMasked);
}
