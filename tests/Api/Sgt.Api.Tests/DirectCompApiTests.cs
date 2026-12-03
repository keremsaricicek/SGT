using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Loyalty.Application.DirectComps;

namespace Sgt.Api.Tests;

/// <summary>Doğrudan comp ve tesis ayarı (Spec 022): gerçek host + PostgreSQL.</summary>
public sealed class DirectCompApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Host_gives_comp_above_threshold_waits_for_second_person_and_cash_comp_emits_finance_event()
    {
        var (host, manager) = await Staff();
        var player = await Register(host);
        var small = await Give(host, player, "Food", 500m);
        var big = await Give(host, player, "Cash", 3_000m);

        var selfApprove = await host.PostAsJsonAsync($"/api/v1/loyalty/direct-comps/{big}/decision", new { approve = true, reasonCode = "COMP" });
        var approve = await manager.PostAsJsonAsync($"/api/v1/loyalty/direct-comps/{big}/decision", new { approve = true, reasonCode = "COMP" });
        var twice = await manager.PostAsJsonAsync($"/api/v1/loyalty/direct-comps/{big}/decision", new { approve = false, reasonCode = "COMP" });
        var page = await host.GetFromJsonAsync<DirectCompPage>($"/api/v1/loyalty/direct-comps?playerId={player}&take=1");
        var pending = await host.GetFromJsonAsync<DirectCompPage>("/api/v1/loyalty/direct-comps?status=Pending");

        Assert.Equal(HttpStatusCode.Forbidden, selfApprove.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Single(page!.Items);
        Assert.NotNull(page.NextBeforeId);
        Assert.DoesNotContain(pending!.Items, c => c.Id == big);
        Assert.Contains(await Outbox("CashCompGrantedV1", big), x => x);
        Assert.Empty(await Outbox("CashCompGrantedV1", small));
    }

    [Fact]
    public async Task Cash_comp_becomes_a_pending_finance_payout_once_and_it_is_append_only()
    {
        var (host, _) = await Staff();
        var player = await Register(host);
        var cash = await Give(host, player, "Cash", 800m);
        var food = await Give(host, player, "Food", 100m);
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();

        long count = 0;
        for (var i = 0; i < 60 && count == 0; i++)
        {
            await using var q = new NpgsqlCommand($"SELECT count(*) FROM finance.cash_comp_payouts WHERE comp_id = '{cash}' AND status = 'Pending' AND amount = 800 AND currency = 'TRY'", connection);
            count = (long)(await q.ExecuteScalarAsync())!;
            if (count == 0)
            {
                await Task.Delay(500);
            }
        }

        await using var none = new NpgsqlCommand($"SELECT count(*) FROM finance.cash_comp_payouts WHERE comp_id = '{food}'", connection);
        Assert.Equal(1, count);
        Assert.Equal(0L, await none.ExecuteScalarAsync());
        await AssertRejected(connection, "DELETE FROM finance.cash_comp_payouts");
        await AssertRejected(connection, "UPDATE finance.cash_comp_payouts SET status = 'Pending'");
    }

    [Fact]
    public async Task Ceiling_and_idempotency_and_bad_input()
    {
        var (host, _) = await Staff();
        var player = await Register(host);
        var id = Guid.NewGuid();

        var over = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(Guid.NewGuid(), player, "Room", 5_000.01m));
        var first = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(id, player, "Food", 10m));
        var again = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(id, player, "Food", 10m));
        var mismatch = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(id, player, "Food", 11m));
        var badKind = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(Guid.NewGuid(), player, "Gold", 10m));

        Assert.Equal(HttpStatusCode.Forbidden, over.StatusCode);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
    }

    [Fact]
    public async Task Parallel_decisions_of_the_same_comp_succeed_once()
    {
        var (host, manager) = await Staff();
        var player = await Register(host);
        var comp = await Give(host, player, "Room", 2_000m);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            manager.PostAsJsonAsync($"/api/v1/loyalty/direct-comps/{comp}/decision", new { approve = true, reasonCode = "COMP" })));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Parallel_gives_by_the_same_user_cannot_exceed_daily_limit()
    {
        var (host, _) = await Staff();
        var player = await Register(host);

        // Varsayılan günlük toplam 10.000; her biri 3.000 (Pending) → en çok 3 tanesi sığar.
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(Guid.NewGuid(), player, "Room", 3_000m))));

        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    [Fact]
    public async Task Policy_change_is_four_eyes_and_changes_limits()
    {
        var (host, manager) = await Staff();
        var player = await Register(host);
        var proposalId = Guid.NewGuid();

        var propose = await host.PostAsJsonAsync("/api/v1/loyalty/comp-policy/proposals", new { proposalId, maxPerComp = 100m, approvalThreshold = 50m, dailyUserLimit = 1_000m, reasonCode = "POLICY" });
        var self = await host.PostAsJsonAsync($"/api/v1/loyalty/comp-policy/proposals/{proposalId}/decision", new { approve = true, reasonCode = "POLICY" });
        var beforeApprove = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(Guid.NewGuid(), player, "Food", 200m));
        var approve = await manager.PostAsJsonAsync($"/api/v1/loyalty/comp-policy/proposals/{proposalId}/decision", new { approve = true, reasonCode = "POLICY" });
        var after = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(Guid.NewGuid(), player, "Food", 200m));
        var view = await host.GetFromJsonAsync<CompPolicyView>("/api/v1/loyalty/comp-policy");
        var invalid = await host.PostAsJsonAsync("/api/v1/loyalty/comp-policy/proposals", new { proposalId = Guid.NewGuid(), maxPerComp = 10m, approvalThreshold = 50m, dailyUserLimit = 5m, reasonCode = "POLICY" });

        Assert.Equal(HttpStatusCode.Created, propose.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.Created, beforeApprove.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, after.StatusCode);
        Assert.Equal(100m, view!.MaxPerComp);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        // Diğer testler varsayılan ayarı bekler: eski değerlere dön.
        var restore = Guid.NewGuid();
        await host.PostAsJsonAsync("/api/v1/loyalty/comp-policy/proposals", new { proposalId = restore, maxPerComp = 5_000m, approvalThreshold = 1_000m, dailyUserLimit = 10_000m, reasonCode = "POLICY" });
        await manager.PostAsJsonAsync($"/api/v1/loyalty/comp-policy/proposals/{restore}/decision", new { approve = true, reasonCode = "POLICY" });
    }

    [Fact]
    public async Task Database_guards_direct_comps_delete_decided_and_frozen_fields()
    {
        var (host, manager) = await Staff();
        var player = await Register(host);
        var pending = await Give(host, player, "Room", 2_000m);
        var granted = await Give(host, player, "Food", 10m);
        var decided = await Give(host, player, "Room", 2_000m);
        await manager.PostAsJsonAsync($"/api/v1/loyalty/direct-comps/{decided}/decision", new { approve = true, reasonCode = "COMP" });
        await host.PostAsJsonAsync("/api/v1/loyalty/comp-policy/proposals", new { proposalId = Guid.NewGuid(), maxPerComp = 5_000m, approvalThreshold = 1_000m, dailyUserLimit = 10_000m, reasonCode = "POLICY" });
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();

        await AssertRejected(connection, $"DELETE FROM loyalty.direct_comps WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET amount = 1 WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET description = 'x' WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET status = 'Approved', decided_by = requested_by, decided_at = now() WHERE id = '{pending}'");
        // Ret kararında kur/TRY karşılığı değişemez (yalnız onayda kur yeniden okunur).
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET status = 'Rejected', decided_by = gen_random_uuid(), decided_at = now(), try_rate = try_rate + 1 WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET status = 'Rejected', decided_by = gen_random_uuid(), decided_at = now(), try_amount = try_amount + 1 WHERE id = '{pending}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET status = 'Rejected' WHERE id = '{decided}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET try_amount = 1 WHERE id = '{decided}'");
        await AssertRejected(connection, $"UPDATE loyalty.direct_comps SET status = 'Rejected', decided_by = gen_random_uuid(), decided_at = now() WHERE id = '{granted}'");
        await AssertRejected(connection, $"UPDATE loyalty.comp_policy_proposals SET max_per_comp = 1");
        await AssertRejected(connection, "DELETE FROM loyalty.comp_policy_proposals");
    }

    private static object Body(Guid id, Guid player, string kind, decimal amount) =>
        new { compId = id, playerId = player, kind, currency = "TRY", amount, text = "Misafir ikramı", reasonCode = "COMP" };

    private static async Task<Guid> Give(HttpClient host, Guid player, string kind, decimal amount)
    {
        var response = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", Body(Guid.NewGuid(), player, kind, amount));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdResponse>())!.Id;
    }

    private async Task<(HttpClient Host, HttpClient Manager)> Staff()
    {
        var hostUser = UserId.New();
        var managerUser = UserId.New();
        await api.AddUser(hostUser);
        await api.AddUser(managerUser);
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.GrantTo(admin, hostUser, "loyalty.comp:give", "loyalty.comp:view", "loyalty.comp:policy_propose");
        await TestRoles.GrantTo(admin, managerUser, "loyalty.comp:approve", "loyalty.comp:policy_approve");
        return (api.ClientFor(hostUser), api.ClientFor(managerUser));
    }

    private async Task<Guid> Register(HttpClient host)
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create");
        var response = await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Comp", lastName = "Alan", birthDate = "1975-03-03", nationality = "TR", documentType = "NationalId",
            documentNumber = $"C{Guid.NewGuid():N}"[..11], reasonCode = "NEW_PLAYER",
        });
        return (await response.Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;
    }

    private async Task<List<bool>> Outbox(string type, Guid compId)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM loyalty.outbox_messages WHERE type LIKE @t AND payload::text LIKE '%' || @id || '%'", connection);
        command.Parameters.AddWithValue("t", $"%{type}%");
        command.Parameters.AddWithValue("id", compId.ToString());
        return (long)(await command.ExecuteScalarAsync())! > 0 ? [true] : [];
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    private sealed record IdResponse(Guid Id);
}
