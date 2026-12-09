using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Api.Tests;

public sealed class ReportCatalogApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Cage_report_requires_date_range_and_returns_a_page()
    {
        var manager = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(manager, "report.cage:view", "report.reconciliation:view", "report.player:view");
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync("/api/v1/reports/cage")).StatusCode);

        var page = await manager.GetFromJsonAsync<ReportPage>($"/api/v1/reports/cage?from={today}&to={today}&page=1&pageSize=50");
        Assert.Equal("cage", page!.Code);
        Assert.True(page.HasData);

        var recon = await manager.GetFromJsonAsync<ReportPage>($"/api/v1/reports/reconciliation?from={today}&to={today}");
        Assert.Contains(recon!.Rows, r => r[6] == "NoData");

        var players = await manager.GetFromJsonAsync<ReportPage>($"/api/v1/reports/player-value?from={today}&to={today}");
        Assert.True(players!.HasData); // kaynak bağlı: boş tenant'ta veri yok değil, satır yok
    }

    [Fact]
    public async Task Report_endpoint_is_forbidden_without_its_permission()
    {
        var user = api.ClientFor(new Sgt.BuildingBlocks.UserId(Guid.NewGuid()));
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"/api/v1/reports/host?from={today}&to={today}")).StatusCode);
    }
}
