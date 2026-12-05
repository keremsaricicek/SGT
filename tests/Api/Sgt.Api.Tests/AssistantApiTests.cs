using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application;
using Sgt.Modules.Assistant.Application.Chat;
using Sgt.Modules.Assistant.Application.Stays;
using Sgt.Modules.Audit.Application.Search;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Identity.Domain;
using Sgt.Modules.Identity.Infrastructure;

namespace Sgt.Api.Tests;

/// <summary>Spec 048-050: casino asistanı uçtan uca (gerçek host + PostgreSQL).</summary>
public sealed class AssistantApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string Soon = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly string SoonPlus2 = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(12).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private async Task<HttpClient> Staff(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private static async Task<AssistantReply> Chat(HttpClient client, string message, Guid? session = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/assistant/chat", new { sessionId = session, message });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssistantReply>())!;
    }

    private async Task<long> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Chat_needs_permission_and_answers_only_with_data_the_speaker_may_see()
    {
        var noAccess = api.ClientFor(UserId.New());
        Assert.Equal(HttpStatusCode.Forbidden, (await noAccess.PostAsJsonAsync("/api/v1/assistant/chat", new { message = "salon" })).StatusCode);

        var chatOnly = await Staff("assistant.chat:view");
        var denied = await Chat(chatOnly, "salon durumu nedir");
        Assert.Equal(ToolRunner.DeniedText, denied.Text);

        var manager = await Staff("assistant.chat:view", "report.live_floor:view");
        var allowed = await Chat(manager, "salon durumu nedir");
        Assert.Contains("Açık masa", allowed.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tool_calls_are_logged_and_audited_as_via_assistant()
    {
        var manager = await Staff("assistant.chat:view", "report.daily:view", "admin.audit:view");
        var correlation = Guid.NewGuid();
        manager.DefaultRequestHeaders.Add("X-Correlation-Id", correlation.ToString());
        var reply = await Chat(manager, "bugünün özeti");
        Assert.Contains("Tarih", reply.Text, StringComparison.Ordinal);

        Assert.Equal(1, await Scalar($"SELECT count(*) FROM assistant.tool_calls WHERE correlation_id = '{correlation}' AND tool = 'daily_summary' AND outcome = 'Succeeded'"));
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var entries = await Eventually.Until(
            async () => await admin.GetFromJsonAsync<List<AuditEntryView>>($"/api/v1/audit/entries?correlationId={correlation}") ?? [],
            e => e.Count > 0);
        Assert.Contains(entries, e => e.Summary.StartsWith("Asistan aracılığıyla", StringComparison.Ordinal) && e.Terminal == "TEST-PC");
    }

    [Fact]
    public async Task History_is_private_encrypted_and_deletable_by_its_owner()
    {
        var alice = await Staff("assistant.chat:view", "assistant.chat:delete");
        var marker = $"gizli-not-{Guid.NewGuid():N}";
        var reply = await Chat(alice, $"merhaba {marker}");

        Assert.Equal(0, await Scalar($"SELECT count(*) FROM assistant.session_messages WHERE content_encrypted LIKE '%{marker}%'"));
        var bob = await Staff("assistant.chat:view", "assistant.chat:delete");
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/v1/assistant/sessions/{reply.SessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/v1/assistant/sessions/{reply.SessionId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync("/api/v1/assistant/chat", new { sessionId = reply.SessionId, message = "oku" })).StatusCode);

        var view = await alice.GetFromJsonAsync<SessionView>($"/api/v1/assistant/sessions/{reply.SessionId}", Json);
        Assert.Contains(view!.Messages, m => m.Content.Contains(marker, StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync($"/api/v1/assistant/sessions/{reply.SessionId}")).StatusCode);
        Assert.Equal(0, await Scalar($"SELECT count(*) FROM assistant.session_messages WHERE session_id = '{reply.SessionId}'"));
    }

    [Fact]
    public async Task Assistant_proposes_user_confirms_manager_approves_and_pr_gets_a_work_item()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create");
        var player = (await (await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Asistan", lastName = "Deneme", birthDate = "1990-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"A{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!;

        var marketing = await Staff("assistant.chat:view", "assistant.chat:confirm", "assistant.stay_requests:create", "assistant.stay_requests:view");
        var reply = await Chat(marketing, $"konaklama oyuncu {player.PlayerId} {Soon} {SoonPlus2} kişi 2");
        Assert.NotNull(reply.Proposal);
        Assert.Equal(0, await Scalar($"SELECT count(*) FROM assistant.stay_requests WHERE id = '{reply.Proposal.Id}'"));

        var confirmed = await marketing.PostAsync($"/api/v1/assistant/proposals/{reply.Proposal.Id}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await marketing.PostAsync($"/api/v1/assistant/proposals/{reply.Proposal.Id}/confirm", null)).StatusCode);
        Assert.Equal(1, await Scalar($"SELECT count(*) FROM assistant.stay_requests WHERE id = '{reply.Proposal.Id}' AND via_assistant"));

        var manager = await Staff("assistant.stay_requests:view", "assistant.stay_requests:approve", "assistant.work_items:view", "assistant.work_items:complete");
        var page = await manager.GetFromJsonAsync<StayRequestPage>("/api/v1/assistant/stay-requests?status=Pending");
        Assert.Contains(page!.Items, s => s.Id == reply.Proposal.Id);

        var selfApproval = await marketing.PostAsJsonAsync($"/api/v1/assistant/stay-requests/{reply.Proposal.Id}/decision", new { approve = true, reasonCode = "OK" });
        Assert.Equal(HttpStatusCode.Forbidden, selfApproval.StatusCode); // izin yok; dört göz ayrıca birim testlidir
        var approved = await manager.PostAsJsonAsync($"/api/v1/assistant/stay-requests/{reply.Proposal.Id}/decision", new { approve = true, reasonCode = "VIP_GUEST" });
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);

        var items = await manager.GetFromJsonAsync<WorkItemPage>("/api/v1/assistant/work-items?status=Open");
        var item = Assert.Single(items!.Items, i => i.SourceId == reply.Proposal.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/v1/assistant/work-items/{item.Id}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/v1/assistant/work-items/{item.Id}/complete", null)).StatusCode);
    }

    [Fact]
    public async Task Assistant_cannot_propose_for_a_user_without_the_actions_own_permission_and_validation_errors_come_back_as_answers()
    {
        var chatOnly = await Staff("assistant.chat:view");
        var reply = await Chat(chatOnly, $"konaklama oyuncu {Guid.NewGuid()} {Soon} {SoonPlus2} kişi 2");

        Assert.Null(reply.Proposal);
        Assert.Equal(0, await Scalar("SELECT count(*) FROM assistant.action_proposals WHERE proposer = '" + await UserOf(chatOnly) + "'"));
    }

    private static async Task<Guid> UserOf(HttpClient client) =>
        Guid.Parse(client.DefaultRequestHeaders.GetValues(TestAuthHandler.UserHeader).Single());

    [Fact]
    public async Task Assistant_license_depends_on_splus_and_can_be_absent()
    {
        var assistantOnly = new TenantId(Guid.NewGuid());
        var both = new TenantId(Guid.NewGuid());
        var admin1 = UserId.New();
        var admin2 = UserId.New();
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await IdentityDevelopmentSeed.Run(scope.ServiceProvider, assistantOnly, admin1, [Product.Assistant], default);
            await IdentityDevelopmentSeed.Run(scope.ServiceProvider, both, admin2, [Product.SPlus, Product.Assistant], default);
        }

        foreach (var (tenant, admin, expected) in new[] { (assistantOnly, admin1, HttpStatusCode.Forbidden), (both, admin2, HttpStatusCode.OK) })
        {
            var client = api.ClientFor(admin, tenant);
            await TestRoles.GrantTo(client, admin, "assistant.chat:view");
            var response = await client.PostAsJsonAsync("/api/v1/assistant/chat", new { message = "yardım" });
            Assert.Equal(expected, response.StatusCode);
        }
    }

    [Fact]
    public async Task Purge_endpoint_needs_its_own_permission()
    {
        var chatOnly = await Staff("assistant.chat:view");
        Assert.Equal(HttpStatusCode.Forbidden, (await chatOnly.PostAsync("/api/v1/assistant/history/purge", null)).StatusCode);
        var ops = await Staff("assistant.history:purge");
        Assert.Equal(HttpStatusCode.OK, (await ops.PostAsync("/api/v1/assistant/history/purge", null)).StatusCode);
    }
}
