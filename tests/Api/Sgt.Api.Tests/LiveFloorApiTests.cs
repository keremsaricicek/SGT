using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Panel;
using Sgt.Modules.Reporting.Application.Targets;

namespace Sgt.Api.Tests;

/// <summary>Spec 030: canlı salon, yönetici paneli ve dört gözlü hedef — gerçek host + PostgreSQL.</summary>
public sealed class LiveFloorApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Live_floor_requires_permission_validates_paging_and_returns_update_time()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var viewer = UserId.New();
        var nobody = UserId.New();
        await api.AddUser(viewer);
        await api.AddUser(nobody);
        await TestRoles.GrantTo(admin, viewer, "report.live_floor:view");

        var denied = await api.ClientFor(nobody).GetAsync("/api/v1/reports/live-floor");
        var badPage = await api.ClientFor(viewer).GetAsync("/api/v1/reports/live-floor?pageSize=101");
        var view = await api.ClientFor(viewer).GetFromJsonAsync<LiveFloorView>("/api/v1/reports/live-floor");

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPage.StatusCode);
        Assert.False(view!.FloorAvailable); // salon verisini sağlayan modül sözleşmesi henüz yok
        Assert.False(view.IsStale);
        Assert.True(view.UpdatedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Target_is_four_eyed_and_shows_up_in_management_panel()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var maker = UserId.New();
        var checker = UserId.New();
        await api.AddUser(maker);
        await api.AddUser(checker);
        await TestRoles.GrantTo(admin, maker, "report.targets:propose", "report.daily:view");
        await TestRoles.GrantTo(admin, checker, "report.targets:approve");
        var makerClient = Terminal(api.ClientFor(maker));
        var checkerClient = Terminal(api.ClientFor(checker));

        var bad = await makerClient.PostAsJsonAsync("/api/v1/reports/targets/proposals", new { requestId = Guid.NewGuid(), period = "Daily", kind = "WinTarget", currency = "JPY", amount = 5m, note = "x", reasonCode = "TARGET" });
        var created = await makerClient.PostAsJsonAsync("/api/v1/reports/targets/proposals", new { requestId = Guid.NewGuid(), period = "Daily", kind = "WinTarget", currency = "GBP", amount = 123456.50m, note = "Aralık", reasonCode = "TARGET" });
        var id = (await created.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var self = await makerClient.PostAsJsonAsync($"/api/v1/reports/targets/proposals/{id}/decision", new { approve = true, reasonCode = "TARGET" });
        var approved = await checkerClient.PostAsJsonAsync($"/api/v1/reports/targets/proposals/{id}/decision", new { approve = true, reasonCode = "TARGET" });
        var twice = await checkerClient.PostAsJsonAsync($"/api/v1/reports/targets/proposals/{id}/decision", new { approve = false, reasonCode = "TARGET" });
        var panelRes = await makerClient.GetAsync("/api/v1/reports/management-panel"); Assert.True(panelRes.IsSuccessStatusCode, await panelRes.Content.ReadAsStringAsync()); var panel = await panelRes.Content.ReadFromJsonAsync<ManagementPanel>();
        var future = await makerClient.GetAsync("/api/v1/reports/management-panel?date=2999-01-01");
        var list = await makerClient.GetFromJsonAsync<TargetProposalPage>("/api/v1/reports/targets/proposals?status=Approved");

        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Contains(panel!.Rows, r => r is { Currency: "GBP", Period: "Daily", Kind: "WinTarget", Target: 123456.50m });
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Contains(list!.Items, i => i.Id == id);
    }

    private static HttpClient Terminal(HttpClient client)
    {
        client.DefaultRequestHeaders.Add("X-Terminal", "TV-1");
        return client;
    }

    private sealed record IdResponse(Guid Id);
}
