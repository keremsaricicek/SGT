using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;

namespace Sgt.Api.Tests;

public sealed class ReportExportApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Export_runs_in_background_and_only_the_requester_downloads()
    {
        var owner = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(owner, "report.export:run", "report.cage:view");
        var requestId = Guid.NewGuid();

        var created = await owner.PostAsJsonAsync("/api/v1/reports/exports", new { requestId, reportCode = "cage", from = Today, to = Today, format = "Csv", reasonCode = "REPORT_EXPORT" });
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);

        ExportJobView? view = null;
        for (var i = 0; i < 60 && view?.Status is not "Completed" and not "Failed"; i++)
        {
            await Task.Delay(500);
            view = await owner.GetFromJsonAsync<ExportJobView>($"/api/v1/reports/exports/{requestId}");
        }

        Assert.Equal("Completed", view!.Status);
        var download = await owner.GetAsync($"/api/v1/reports/exports/{requestId}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.StartsWith("text/csv", download.Content.Headers.ContentType!.ToString(), StringComparison.Ordinal);
        Assert.Contains("Gün;Para birimi", System.Text.Encoding.UTF8.GetString(await download.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);

        var stranger = api.ClientFor(new UserId(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync($"/api/v1/reports/exports/{requestId}")).StatusCode);
    }

    [Fact]
    public async Task Export_requires_the_reports_own_permission_and_a_valid_range()
    {
        var owner = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(owner, "report.export:run");
        var user = api.ClientFor(new UserId(Guid.NewGuid()));

        var noReportPermission = await user.PostAsJsonAsync("/api/v1/reports/exports", new { requestId = Guid.NewGuid(), reportCode = "host", from = Today, to = Today, format = "Pdf", reasonCode = "REPORT_EXPORT" });
        Assert.Equal(HttpStatusCode.Forbidden, noReportPermission.StatusCode);

        var noRange = await owner.PostAsJsonAsync("/api/v1/reports/exports", new { requestId = Guid.NewGuid(), reportCode = "cage", format = "Csv", reasonCode = "REPORT_EXPORT" });
        Assert.Equal(HttpStatusCode.BadRequest, noRange.StatusCode);
    }
}
