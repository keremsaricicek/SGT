using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Ports;

namespace Sgt.Api.Tests;

/// <summary>Spec 084: gece denetimi zamanlayıcı ayarı ve çalıştırıcı (gerçek PostgreSQL): varsayılan kapalı, çift çalışma yok, eksik günler sırayla kapanır.</summary>
public sealed class NightAuditScheduleApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private static string Fmt(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessCalendar.TimeZone).DateTime);

    [Fact]
    public async Task Settings_default_off_validate_and_require_configure_permission()
    {
        var admin = await UserWith("hotel.night_audit:configure");
        var viewer = await UserWith("hotel.night_audit:run");
        var settings = await admin.GetFromJsonAsync<JsonObject>("/api/v1/hotel/night-audit-settings");
        Assert.False((bool)settings!["enabled"]!);
        Assert.Equal("03:00", (string)settings["runAt"]!);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync("/api/v1/hotel/night-audit-settings", new { enabled = true, reasonCode = "SCHED" })).StatusCode);
        foreach (var bad in new[] { "25:00", "3", "03:60", "abc" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/hotel/night-audit-settings", new { enabled = true, runAt = bad, reasonCode = "SCHED" })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/v1/hotel/night-audit-settings", new { enabled = true, runAt = "04:30" })).StatusCode); // gerekçe zorunlu
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/v1/hotel/night-audit-settings", new { enabled = true, runAt = "04:30", reasonCode = "SCHED" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/v1/hotel/night-audit-settings", new { enabled = false, reasonCode = "SCHED" })).StatusCode); // saat korunur
        var after = await admin.GetFromJsonAsync<JsonObject>("/api/v1/hotel/night-audit-settings");
        Assert.False((bool)after!["enabled"]!);
        Assert.Equal("04:30", (string)after["runAt"]!);
    }

    [Fact]
    public async Task Runner_catches_up_missing_days_once_and_parallel_triggers_do_not_double_run()
    {
        var admin = await UserWith("hotel.night_audit:configure", "hotel.night_audit:run");
        var tenant = ApiFactory.Tenant;
        // Son kapanan gün 3 gün önce: eksik 2 gün (D-2, D-1) zamanlayıcıyla kapanır.
        var seed = Today.AddDays(-3);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/v1/hotel/night-audits", new { businessDate = Fmt(seed), reasonCode = "HOTEL" })).StatusCode);

        await using var scope = api.Services.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ScheduledNightAuditRunner>();
        Assert.Equal(0, (await runner.RunTenant(new NightAuditSchedule(tenant, false, new TimeOnly(0, 0)), default)).Value); // kapalı: çalışmaz

        var closedCounts = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var s = api.Services.CreateAsyncScope();
            var result = await s.ServiceProvider.GetRequiredService<ScheduledNightAuditRunner>().RunTenant(new NightAuditSchedule(tenant, true, new TimeOnly(0, 0)), default);
            return result.IsSuccess ? result.Value : -1;
        }));
        // Paralel tetiklerden bazıları eşzamanlılık nedeniyle -1 dönebilir; yeni yazılan gün toplamı tam 2'dir.
        Assert.Equal(2, closedCounts.Where(c => c > 0).Sum());

        var list = await admin.GetFromJsonAsync<JsonArray>("/api/v1/hotel/night-audits?take=10");
        var days = list!.Select(r => (string)r!["businessDate"]!).ToList();
        Assert.Contains(Fmt(Today.AddDays(-1)), days);
        Assert.Contains(Fmt(Today.AddDays(-2)), days);
        Assert.Equal(days.Count, days.Distinct().Count());

        var again = await scope.ServiceProvider.GetRequiredService<ScheduledNightAuditRunner>().RunTenant(new NightAuditSchedule(tenant, true, new TimeOnly(0, 0)), default);
        Assert.Equal(0, again.Value); // ikinci tetik etkisiz
    }
}
