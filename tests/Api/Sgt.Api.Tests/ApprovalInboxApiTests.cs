using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>Spec 071: ortak onay kutusu; tüm modül kaynaklarının SQL'i gerçek PostgreSQL'de çalışır, izin süzgeci ve dört göz bayrağı doğrulanır.</summary>
public sealed class ApprovalInboxApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    [Fact]
    public async Task Inbox_lists_pending_requests_by_permission_and_every_source_query_runs()
    {
        await (await UserWith("slot.inventory:define")).PostAsJsonAsync("/api/v1/slot/machines", new { assetNumber = "TITO-1", location = "S", brand = "D", model = "M", denomination = 0.05m, currency = "TRY", theoreticalHoldPercent = 10m, reasonCode = "SETUP" });
        var issuer = await UserWith("slot.tito:issue_manual");
        var cashier = await UserWith("cage.tito:redeem");
        var approver = await UserWith("approvals.inbox:view", "cage.tito:approve");
        var viewerOnly = await UserWith("approvals.inbox:view");
        var nobody = await UserWith("cage.tito:view");
        var id = Guid.NewGuid();
        var number = string.Concat(Guid.NewGuid().ToByteArray().Take(9).Select(b => (b % 10).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(HttpStatusCode.Created, (await issuer.PostAsJsonAsync("/api/v1/slot/tito", new { ticketId = id, validationNumber = number, assetNumber = "TITO-1", amount = 9_000m, currency = "TRY", issuedAt = DateTimeOffset.UtcNow.AddMinutes(-2), reasonCode = "TITO_PRINT" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.PostAsJsonAsync("/api/v1/slot/tito/redeem", new { validationNumber = number, reasonCode = "TITO_CAGE" })).StatusCode);

        var page = await approver.GetFromJsonAsync<JsonObject>("/api/v1/approvals/pending?limit=100");
        Assert.Empty(page!["unavailableModules"]!.AsArray()); // Finance + Slot tablolarının tümü sorgulanabilir
        var item = page["items"]!.AsArray().Single(i => i!["id"]!.GetValue<Guid>() == id)!;
        Assert.Equal("cage.tito:approve", (string)item["approvePermission"]!);
        Assert.True((bool)item["canDecide"]!);
        Assert.Equal($"/api/v1/slot/tito/{id}/redeem-decision", (string)item["decisionPath"]!);

        var other = await viewerOnly.GetFromJsonAsync<JsonObject>("/api/v1/approvals/pending?limit=100"); // karar izni yok → satır gizli
        Assert.DoesNotContain(other!["items"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == id);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync("/api/v1/approvals/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await approver.GetAsync("/api/v1/approvals/pending?cursor=zzz")).StatusCode);
    }
}
