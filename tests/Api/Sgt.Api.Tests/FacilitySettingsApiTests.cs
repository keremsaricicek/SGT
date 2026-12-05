using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Settings;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Spec 019 KK4 (tesis ayarı) ve el sonucu tüketicisi: gerçek host + PostgreSQL.</summary>
public sealed class FacilitySettingsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static int _terminal;

    private static JsonElement MarkerDoc(int days) =>
        JsonDocument.Parse($$"""{"singleMarkerCeiling":{"TRY":1000000,"EUR":30000,"GBP":30000,"USD":30000},"maxTermDays":{{days}}}""").RootElement.Clone();

    [Fact]
    public async Task Setting_change_is_validated_four_eyed_versioned_and_changes_behavior()
    {
        var (proposer, approver, cashier) = await Staff();
        var initial = await proposer.GetFromJsonAsync<FacilitySettings>("/api/v1/settings/finance");

        var bad = await proposer.PostAsJsonAsync("/api/v1/settings/finance/proposals", new { requestId = Guid.NewGuid(), scope = "Marker", document = MarkerDoc(0), note = "Hatalı", reasonCode = "SETTING" });
        var badScope = await proposer.PostAsJsonAsync("/api/v1/settings/finance/proposals", new { requestId = Guid.NewGuid(), scope = "Nope", document = MarkerDoc(5), note = "x", reasonCode = "SETTING" });
        var key = Guid.NewGuid();
        var body = new { requestId = key, scope = "Marker", document = MarkerDoc(5), note = "Vade kısaltma", reasonCode = "SETTING" };
        var created = await proposer.PostAsJsonAsync("/api/v1/settings/finance/proposals", body);
        var id = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var repeat = await proposer.PostAsJsonAsync("/api/v1/settings/finance/proposals", body);
        var mismatch = await proposer.PostAsJsonAsync("/api/v1/settings/finance/proposals", new { requestId = key, scope = "Marker", document = MarkerDoc(6), note = "Vade kısaltma", reasonCode = "SETTING" });
        var self = await proposer.PostAsJsonAsync($"/api/v1/settings/finance/proposals/{id}/decision", new { approve = true, reasonCode = "SETTING" });
        var noPermission = await cashier.PostAsJsonAsync($"/api/v1/settings/finance/proposals/{id}/decision", new { approve = true, reasonCode = "SETTING" });
        var stale = (await (await proposer.PostAsJsonAsync("/api/v1/settings/finance/proposals", new { requestId = Guid.NewGuid(), scope = "Marker", document = MarkerDoc(9), note = "Eski", reasonCode = "SETTING" })).Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var approved = await approver.PostAsJsonAsync($"/api/v1/settings/finance/proposals/{id}/decision", new { approve = true, reasonCode = "SETTING" });
        var twice = await approver.PostAsJsonAsync($"/api/v1/settings/finance/proposals/{id}/decision", new { approve = true, reasonCode = "SETTING" });
        var staleApprove = await approver.PostAsJsonAsync($"/api/v1/settings/finance/proposals/{stale}/decision", new { approve = true, reasonCode = "SETTING" });
        var current = await proposer.GetFromJsonAsync<FacilitySettings>("/api/v1/settings/finance");
        var page = await proposer.GetFromJsonAsync<SettingProposalPage>("/api/v1/settings/finance/proposals?scope=Marker&status=Approved");

        Assert.All(initial!.Items, i => Assert.True(i.IsDefault));
        Assert.Equal(5, initial.Items.Count);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badScope.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(id, (await repeat.Content.ReadFromJsonAsync<IdResponse>())!.Id);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noPermission.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, staleApprove.StatusCode);
        var marker = current!.Items.Single(i => i.Scope == "Marker");
        Assert.Equal((1, false), (marker.Version, marker.IsDefault));
        Assert.Contains("\"maxTermDays\":5", marker.Document);
        Assert.Equal(id, Assert.Single(page!.Items).Id);

        // Davranış: vade tavanı artık 5 gün (varsayılan 60).
        var player = await RegisterPlayer(cashier);
        var shift = await OpenShift(cashier);
        string Due(int days) => DateOnly.FromDateTime(DateTime.UtcNow.AddDays(days)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var tooLong = await cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId = shift, currency = "TRY", amount = 100m, dueDate = Due(10), note = "Marker", reasonCode = "MARKER" });
        var ok = await cashier.PostAsJsonAsync("/api/v1/markers", new { requestId = Guid.NewGuid(), playerId = player, shiftId = shift, currency = "TRY", amount = 100m, dueDate = Due(3), note = "Marker", reasonCode = "MARKER" });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);

        // Veritabanı: sürüm ve karar verilmiş öneri değişmez, silinmez; sahte sürüm reddedilir.
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await AssertRejected(connection, "UPDATE finance.facility_setting_versions SET document = '{}'");
        await AssertRejected(connection, "DELETE FROM finance.facility_setting_versions");
        await AssertRejected(connection, $"UPDATE finance.facility_setting_proposals SET status = 'Rejected' WHERE id = '{id}'");
        await AssertRejected(connection, $"UPDATE finance.facility_setting_proposals SET document = '{{}}' WHERE id = '{stale}'");
        await AssertRejected(connection, "DELETE FROM finance.facility_setting_proposals");
        await AssertRejected(connection, $"INSERT INTO finance.facility_setting_versions (tenant_id, scope, version, document, proposal_id, approved_by, approved_at) VALUES ('{ApiFactory.Tenant.Value}', 'Marker', 2, '{{}}', '{stale}', gen_random_uuid(), now())");
    }

    [Fact]
    public async Task Hand_event_is_booked_once_and_a_rejected_hand_is_recorded_with_an_audit_event()
    {
        var (_, _, cashier) = await Staff();
        var player = await RegisterPlayer(cashier);
        var shift = await OpenShift(cashier);
        await cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId = shift, instrument = "Chips", currency = "TRY", amount = 10_000m, reasonCode = "BUYIN" });

        var loss = Event(player, -4_000m);
        var win = Event(player, 5_000m); // masada yalnız 4.000 stok var
        await Deliver(loss);
        await Deliver(loss);
        await Deliver(loss with { EventId = Guid.NewGuid() });
        await Deliver(win);
        await Deliver(win with { EventId = Guid.NewGuid() });

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.player_account_transactions WHERE id = '{loss.RequestId}' AND kind = 'HandResult' AND amount = -4000"));
        Assert.Equal(0L, await Scalar(connection, $"SELECT count(*) FROM finance.player_account_transactions WHERE id = '{win.RequestId}'"));
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.rejected_hand_results WHERE request_id = '{win.RequestId}' AND error_code = 'Finance.TableInsufficient'"));
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.outbox_messages WHERE type LIKE '%HandResultRejectedV1%' AND payload::text LIKE '%{win.RequestId}%'"));
        await AssertRejected(connection, "UPDATE finance.rejected_hand_results SET error_code = 'x'");
        await AssertRejected(connection, "DELETE FROM finance.rejected_hand_results");
    }

    [Fact]
    public async Task Retryable_rejected_hand_is_listed_counted_in_reconciliation_and_summary_and_can_be_reapplied_once_stock_arrives()
    {
        var (_, _, cashier) = await Staff();
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var supervisor = UserId.New();
        var noPermission = UserId.New();
        await api.AddUser(supervisor);
        await api.AddUser(noPermission);
        await TestRoles.GrantTo(admin, supervisor, "account.handrejects:view", "account.handrejects:reapply", "account.reconciliation:view", "report.daily:view");
        await TestRoles.GrantTo(admin, noPermission, "account.player:view");
        var finance = Terminal(api.ClientFor(supervisor));
        var player = await RegisterPlayer(cashier);
        var shift = await OpenShift(cashier);
        await cashier.PostAsJsonAsync($"/api/v1/player-accounts/{player}/buy-ins", new { requestId = Guid.NewGuid(), shiftId = shift, instrument = "Chips", currency = "TRY", amount = 10_000m, reasonCode = "BUYIN" });
        var table = $"RJ-{Guid.NewGuid():N}"[..10];
        var win = Event(player, 5_000m) with { TableCode = table };
        await Deliver(Event(player, -4_000m) with { TableCode = table });
        await Deliver(win); // masada 4.000 var: geçici red

        var retryable = await finance.GetFromJsonAsync<RejectedHandPage>("/api/v1/player-accounts/rejected-hands?status=Retryable&limit=100");
        var rejectedOnly = await finance.GetFromJsonAsync<RejectedHandPage>("/api/v1/player-accounts/rejected-hands?status=Rejected&limit=100");
        var reconciliation = await finance.GetFromJsonAsync<Sgt.Modules.Finance.Application.Ports.AccountReconciliation>("/api/v1/player-accounts/reconciliation");
        var summary = await Summary(finance);
        Assert.Contains(retryable!.Items, i => i.RequestId == win.RequestId && i.ErrorCode == "Finance.TableInsufficient" && i.Status == "Retryable");
        Assert.DoesNotContain(rejectedOnly!.Items, i => i.RequestId == win.RequestId);
        Assert.False(reconciliation!.Balanced);
        Assert.Contains(reconciliation.UnappliedHands!, u => u.Currency == "TRY" && u.Count >= 1);
        Assert.True(summary >= 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await finance.GetAsync("/api/v1/player-accounts/rejected-hands?status=Nope")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Terminal(api.ClientFor(noPermission)).GetAsync("/api/v1/player-accounts/rejected-hands")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Terminal(api.ClientFor(noPermission)).PostAsJsonAsync($"/api/v1/player-accounts/rejected-hands/{win.RequestId}/reapply", new { reasonCode = "REAPPLY" })).StatusCode);

        var stillShort = await finance.PostAsJsonAsync($"/api/v1/player-accounts/rejected-hands/{win.RequestId}/reapply", new { reasonCode = "REAPPLY" });
        Assert.Equal(HttpStatusCode.Conflict, stillShort.StatusCode);

        await Deliver(Event(player, -2_000m) with { TableCode = table }); // stok 6.000
        var applied = await finance.PostAsJsonAsync($"/api/v1/player-accounts/rejected-hands/{win.RequestId}/reapply", new { reasonCode = "REAPPLY" });
        var again = await finance.PostAsJsonAsync($"/api/v1/player-accounts/rejected-hands/{win.RequestId}/reapply", new { reasonCode = "REAPPLY" });
        var unknown = await finance.PostAsJsonAsync($"/api/v1/player-accounts/rejected-hands/{Guid.NewGuid()}/reapply", new { reasonCode = "REAPPLY" });
        Assert.Equal(HttpStatusCode.NoContent, applied.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var done = await finance.GetFromJsonAsync<RejectedHandPage>("/api/v1/player-accounts/rejected-hands?status=Applied&limit=100");
        Assert.Contains(done!.Items, i => i.RequestId == win.RequestId && i.ResolvedAt != null);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.player_account_transactions WHERE id = '{win.RequestId}' AND kind = 'HandResult' AND amount = 5000"));
        Assert.Equal(1L, await Scalar(connection, $"SELECT count(*) FROM finance.outbox_messages WHERE type LIKE '%HandResultReappliedV1%' AND payload::text LIKE '%{win.RequestId}%'"));
        await AssertRejected(connection, $"UPDATE finance.rejected_hand_results SET status = 'Retryable', resolved_at = NULL WHERE request_id = '{win.RequestId}'");
        await AssertRejected(connection, $"UPDATE finance.rejected_hand_results SET chip_delta = 1 WHERE request_id = '{win.RequestId}'");
        await AssertRejected(connection, $"DELETE FROM finance.rejected_hand_results WHERE request_id = '{win.RequestId}'");
    }

    [Fact]
    public async Task Facility_setting_document_above_the_upper_bound_is_rejected_by_the_database()
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await AssertRejected(connection, $"INSERT INTO finance.facility_setting_proposals (tenant_id, id, scope, document, base_version, requested_by, request_terminal, request_reason_code, request_correlation_id, requested_at, status) VALUES ('{ApiFactory.Tenant.Value}', gen_random_uuid(), 'CompPayout', '{{\"approvalThresholdTry\": 1000000000000}}', 0, gen_random_uuid(), 'T', 'R', gen_random_uuid(), now(), 'Pending')");
    }

    private static async Task<int> Summary(HttpClient finance)
    {
        var s = await finance.GetFromJsonAsync<Sgt.Modules.Reporting.Application.Daily.DailySummary>("/api/v1/reports/daily");
        return s!.Cage.RetryableHandResults;
    }

    private async Task Deliver(PlayerChipsChangedV1 e)
    {
        await using var scope = api.Services.CreateAsyncScope();
        foreach (var handler in scope.ServiceProvider.GetServices<IIntegrationEventHandler<PlayerChipsChangedV1>>()) // el sonucu ve chip getirme tüketicileri
        {
            await handler.Handle(e, default);
        }
    }

    private static PlayerChipsChangedV1 Event(Guid player, decimal delta) => new(
        Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, new AuditContext(UserId.New(), "INSP-1", ReasonCode.Of("HAND"), Guid.NewGuid()),
        Guid.NewGuid(), Guid.NewGuid(), player, Guid.NewGuid(), "BJ-7", "TRY", 2, "Hand", 100m, delta, 1_000m, 100m, 1);

    private async Task<(HttpClient Proposer, HttpClient Approver, HttpClient Cashier)> Staff()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var proposer = UserId.New();
        var approver = UserId.New();
        var cashier = UserId.New();
        foreach (var user in new[] { proposer, approver, cashier })
        {
            await api.AddUser(user);
        }

        await TestRoles.GrantTo(admin, proposer, "settings.finance:propose", "settings.finance:view");
        await TestRoles.GrantTo(admin, approver, "settings.finance:approve");
        await TestRoles.GrantTo(admin, cashier, "player.profile:create", "cage.shift:open", "marker.issue:request", "account.buyin:record");
        return (Terminal(api.ClientFor(proposer)), Terminal(api.ClientFor(approver)), Terminal(api.ClientFor(cashier)));
    }

    private static HttpClient Terminal(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-Terminal");
        client.DefaultRequestHeaders.Add("X-Terminal", $"SET-{Interlocked.Increment(ref _terminal)}");
        return client;
    }

    private static async Task<Guid> RegisterPlayer(HttpClient cashier) =>
        (await (await cashier.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Ayar", lastName = "Deneme", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"S{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;

    private static async Task<Guid> OpenShift(HttpClient cashier)
    {
        var opened = await cashier.PostAsJsonAsync("/api/v1/cage/shifts", new
        {
            opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 100_000m }, new { instrument = "Chips", currency = "TRY", amount = 100_000m } },
            reasonCode = "SHIFT_START",
        });
        return (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }

    private static async Task<long> Scalar(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed record IdResponse(Guid Id);
}
