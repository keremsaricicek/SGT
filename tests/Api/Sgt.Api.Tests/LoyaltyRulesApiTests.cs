using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Application.Rules;
using Sgt.Modules.Loyalty.Application.Summary;

namespace Sgt.Api.Tests;

/// <summary>Loyalty kural seti, harcama sınırı, kademe ve son kullanma toplu işi (Spec 025): gerçek host + PostgreSQL.</summary>
public sealed class LoyaltyRulesApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Rule_set_is_four_eyes_versioned_and_drives_tier_and_redeem_bounds()
    {
        var (proposer, approver) = await Staff();
        var player = await SeedPlayerWithPoints(3_000, DateTimeOffset.UtcNow.AddDays(-1), await Register());
        var id = Guid.NewGuid();

        var invalid = await proposer.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", Proposal(Guid.NewGuid(), silver: 100, gold: 50));
        var propose = await proposer.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", Proposal(id, silver: 500, gold: 2_000, platinum: 10_000, min: 10, max: 100));
        var again = await proposer.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", Proposal(id, silver: 500, gold: 2_000, platinum: 10_000, min: 10, max: 100));
        var mismatch = await proposer.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", Proposal(id, silver: 501, gold: 2_000, platinum: 10_000, min: 10, max: 100));
        var self = await proposer.PostAsJsonAsync($"/api/v1/loyalty/rules/proposals/{id}/decision", new { approve = true, reasonCode = "RULES" });
        var before = await proposer.GetFromJsonAsync<LoyaltyRulesView>("/api/v1/loyalty/rules");
        var approve = await approver.PostAsJsonAsync($"/api/v1/loyalty/rules/proposals/{id}/decision", new { approve = true, reasonCode = "RULES" });
        var after = await proposer.GetFromJsonAsync<LoyaltyRulesView>("/api/v1/loyalty/rules");
        var summary = await proposer.GetFromJsonAsync<LoyaltySummary>($"/api/v1/loyalty/players/{player}");
        var low = await proposer.PostAsJsonAsync("/api/v1/loyalty/comps", new { requestId = Guid.NewGuid(), playerId = player, points = 5L, text = "Bar", reasonCode = "COMP" });
        var high = await proposer.PostAsJsonAsync("/api/v1/loyalty/comps", new { requestId = Guid.NewGuid(), playerId = player, points = 101L, text = "Bar", reasonCode = "COMP" });
        var ok = await proposer.PostAsJsonAsync("/api/v1/loyalty/comps", new { requestId = Guid.NewGuid(), playerId = player, points = 50L, text = "Bar", reasonCode = "COMP" });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Created, propose.StatusCode);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(0, before!.Version);
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);
        Assert.Equal(1, after!.Version);
        Assert.Equal("Gold", summary!.Tier); // 3000 ≥ 2000 (varsayılanla Silver olurdu)
        Assert.Equal(HttpStatusCode.BadRequest, low.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, high.StatusCode);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
    }

    [Fact]
    public async Task Expiry_job_expires_old_points_once_and_parallel_runs_do_not_double_expire()
    {
        var (proposer, approver) = await Staff();
        await Activate(proposer, approver, expiryMonths: 12);
        var old = await SeedPlayerWithPoints(100, DateTimeOffset.UtcNow.AddMonths(-20));
        var fresh = await SeedPlayerWithPoints(80, DateTimeOffset.UtcNow.AddMonths(-1));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessCalendar.TimeZone).DateTime);

        var future = await approver.PostAsJsonAsync("/api/v1/loyalty/jobs/expire-points", new { day = today.AddDays(2), reasonCode = "EXPIRY" });
        var runs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            approver.PostAsJsonAsync("/api/v1/loyalty/jobs/expire-points", new { day = today, batchSize = 1, reasonCode = "EXPIRY" })));
        var rerun = await approver.PostAsJsonAsync("/api/v1/loyalty/jobs/expire-points", new { day = today, reasonCode = "EXPIRY" });

        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.All(runs, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(runs, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, rerun.StatusCode);
        Assert.Equal(0, (await rerun.Content.ReadFromJsonAsync<ExpiryResult>())!.PointsExpired);
        Assert.Equal(0, (await proposer.GetFromJsonAsync<LoyaltySummary>($"/api/v1/loyalty/players/{old}"))!.Balance);
        Assert.Equal(80, (await proposer.GetFromJsonAsync<LoyaltySummary>($"/api/v1/loyalty/players/{fresh}"))!.Balance);
        Assert.Equal(1L, await Scalar($"SELECT count(*) FROM loyalty.points_entries WHERE player_id = '{old}' AND kind = 'Expired'"));
    }

    [Fact]
    public async Task Database_guards_rule_sets_proposals_and_expiry_uniqueness()
    {
        var (proposer, approver) = await Staff();
        await Activate(proposer, approver, expiryMonths: 6);
        var pending = Guid.NewGuid();
        await proposer.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", Proposal(pending, silver: 500, gold: 2_000));
        var player = await SeedPlayerWithPoints(10, DateTimeOffset.UtcNow.AddMonths(-30));
        var run = Guid.NewGuid();
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();

        await AssertRejected(connection, "UPDATE loyalty.rule_sets SET try_per_point = 1");
        await AssertRejected(connection, "DELETE FROM loyalty.rule_sets");
        await AssertRejected(connection, $"UPDATE loyalty.rule_proposals SET try_per_point = 1 WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE loyalty.rule_proposals SET status = 'Approved', decided_by = requested_by, decided_at = now() WHERE id = '{pending}'");
        await AssertRejected(connection, "DELETE FROM loyalty.rule_proposals");
        await AssertRejected(connection, "UPDATE loyalty.rule_proposals SET status = 'Rejected' WHERE status <> 'Pending'");
        await AssertRejected(connection, "UPDATE loyalty.points_entries SET points = 0");
        await AssertRejected(connection, "DELETE FROM loyalty.points_entries");

        var insert = $"""
            INSERT INTO loyalty.points_entries (id, tenant_id, player_id, kind, points, source_id, actor_id, terminal, reason_code, correlation_id, at)
            VALUES (gen_random_uuid(), '{ApiFactory.Tenant.Value}', '{player}', 'Expired', -1, '{run}', gen_random_uuid(), 'T', 'R', gen_random_uuid(), now())
            """;
        await using (var first = new NpgsqlCommand(insert, connection))
        {
            await first.ExecuteNonQueryAsync();
        }

        await AssertRejected(connection, insert); // aynı çalıştırma anahtarıyla ikinci süre dolumu yok
    }

    private static object Proposal(Guid id, long silver, long gold, long platinum = 20_000, long min = 1, long max = 100_000, int months = 0) =>
        new { proposalId = id, tryPerPoint = 100m, minRedeemPoints = min, maxRedeemPoints = max, silverFrom = silver, goldFrom = gold, platinumFrom = platinum, expiryMonths = months, reasonCode = "RULES" };

    private static async Task Activate(HttpClient proposer, HttpClient approver, int expiryMonths)
    {
        var id = Guid.NewGuid();
        await proposer.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", Proposal(id, 1_000, 5_000, months: expiryMonths));
        var result = await approver.PostAsJsonAsync($"/api/v1/loyalty/rules/proposals/{id}/decision", new { approve = true, reasonCode = "RULES" });
        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
    }

    private async Task<(HttpClient Proposer, HttpClient Approver)> Staff()
    {
        var a = UserId.New();
        var b = UserId.New();
        await api.AddUser(a);
        await api.AddUser(b);
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.GrantTo(admin, a, "loyalty.rules:propose", "loyalty.rules:view", "loyalty.points:view", "loyalty.comp:request");
        await TestRoles.GrantTo(admin, b, "loyalty.rules:approve", "loyalty.rules:run_expiry", "loyalty.rules:view");
        return (api.ClientFor(a), api.ClientFor(b));
    }

    /// <summary>Yaşlı puanı API ile üretmek mümkün olmadığından hesap ve kazanım kaydı doğrudan eklenir (yalnız INSERT; tetikleyici izin verir).</summary>
    private async Task<Guid> SeedPlayerWithPoints(long points, DateTimeOffset at, Guid? existing = null)
    {
        var player = existing ?? Guid.NewGuid();
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"""
            INSERT INTO loyalty.accounts (tenant_id, player_id, entry_count) VALUES ('{ApiFactory.Tenant.Value}', '{player}', 1);
            INSERT INTO loyalty.points_entries (id, tenant_id, player_id, kind, points, source_id, actor_id, terminal, reason_code, correlation_id, at)
            VALUES (gen_random_uuid(), '{ApiFactory.Tenant.Value}', '{player}', 'Earned', {points}, gen_random_uuid(), gen_random_uuid(), 'T', 'R', gen_random_uuid(), @at);
            """, connection);
        command.Parameters.AddWithValue("at", at);
        await command.ExecuteNonQueryAsync();
        return player;
    }

    private async Task<Guid> Register()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create");
        var response = await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Kural", lastName = "Oyuncu", birthDate = "1975-03-03", nationality = "TR", documentType = "NationalId",
            documentNumber = $"R{Guid.NewGuid():N}"[..11], reasonCode = "NEW_PLAYER",
        });
        return (await response.Content.ReadFromJsonAsync<Sgt.Modules.CasinoPlayer.Application.Profile.PlayerRegistered>())!.PlayerId;
    }

    private async Task<long> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
