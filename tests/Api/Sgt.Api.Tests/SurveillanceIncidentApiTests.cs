using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Npgsql;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>Spec 082: gözetim olay günlüğü ve olay raporu (gerçek PostgreSQL).</summary>
public sealed class SurveillanceIncidentApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private static object Body(Guid id, string title = "Şüpheli bahis") => new
    {
        incidentId = id, title, category = "Cheating", severity = "High", location = "Masa 4", cameraRef = "CAM-3 10:02", playerNumber = "P-100",
        description = "Gözlem", occurredAt = DateTimeOffset.UtcNow.AddHours(-1), reasonCode = "SURV",
    };

    [Fact]
    public async Task Incident_lifecycle_open_note_close_with_four_eyes_and_report()
    {
        var a = await UserWith("surveillance.incidents:open", "surveillance.incidents:note", "surveillance.incidents:close");
        var b = await UserWith("surveillance.incidents:approve_close", "approvals.inbox:view");
        var id = Guid.NewGuid();
        var body = Body(id);
        Assert.Equal(HttpStatusCode.Created, (await a.PostAsJsonAsync("/api/v1/audit/incidents", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await a.PostAsJsonAsync("/api/v1/audit/incidents", body)).StatusCode); // aynı anahtar + içerik: aynı sonuç
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync("/api/v1/audit/incidents", Body(id, "Başka"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/v1/audit/incidents", new { incidentId = Guid.NewGuid(), title = new string('x', 201), category = "Cheating", severity = "Low", location = "L", description = "d", occurredAt = DateTimeOffset.UtcNow, reasonCode = "SURV" })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-requests", new { resolution = "Çözüldü", reasonCode = "SURV" })).StatusCode); // kanıt notu yok
        var note = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/notes", new { noteId = note, text = "Görüntü incelendi", reasonCode = "SURV" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/notes", new { noteId = note, text = "Görüntü incelendi", reasonCode = "SURV" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/notes", new { noteId = note, text = "Farklı", reasonCode = "SURV" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-requests", new { resolution = "Çözüldü", reasonCode = "SURV" })).StatusCode);

        var inbox = await b.GetFromJsonAsync<JsonObject>("/api/v1/approvals/pending?limit=100");
        var item = inbox!["items"]!.AsArray().Single(i => i!["id"]!.GetValue<Guid>() == id)!;
        Assert.Equal("surveillance.incidents:approve_close", (string)item["approvePermission"]!);

        var self = await UserWith("surveillance.incidents:close", "surveillance.incidents:approve_close");
        Assert.Equal(HttpStatusCode.NoContent, (await b.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-decision", new { approve = true, reasonCode = "SURV" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-decision", new { approve = true, reasonCode = "SURV" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/notes", new { noteId = Guid.NewGuid(), text = "geç", reasonCode = "SURV" })).StatusCode);
        Assert.NotNull(self);

        var report = await b.GetFromJsonAsync<JsonObject>($"/api/v1/audit/incidents/{id}/report");
        Assert.Equal("Closed", (string)report!["status"]!);
        Assert.Single(report["notes"]!.AsArray());
        Assert.Equal(["Opened", "NoteAdded", "CloseRequested", "Closed"], report["timeline"]!.AsArray().Select(e => (string)e!["kind"]!));
        var list = await b.GetFromJsonAsync<JsonObject>("/api/v1/audit/incidents?status=Closed&category=Cheating");
        Assert.Contains(list!["items"]!.AsArray(), i => i!["id"]!.GetValue<Guid>() == id);
    }

    [Fact]
    public async Task Requester_cannot_approve_own_close_and_rejection_reopens()
    {
        var both = await UserWith("surveillance.incidents:open", "surveillance.incidents:note", "surveillance.incidents:close", "surveillance.incidents:approve_close");
        var other = await UserWith("surveillance.incidents:approve_close");
        var id = Guid.NewGuid();
        await both.PostAsJsonAsync("/api/v1/audit/incidents", Body(id));
        await both.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/notes", new { noteId = Guid.NewGuid(), text = "kanıt", reasonCode = "SURV" });
        await both.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-requests", new { resolution = "ok", reasonCode = "SURV" });
        Assert.Equal(HttpStatusCode.Forbidden, (await both.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-decision", new { approve = true, reasonCode = "SURV" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-decision", new { approve = false, reasonCode = "SURV" })).StatusCode);
        var report = await both.GetFromJsonAsync<JsonObject>($"/api/v1/audit/incidents/{id}");
        Assert.Equal("Open", (string)report!["status"]!);
    }

    [Fact]
    public async Task Parallel_close_decisions_and_duplicate_opens_leave_one_result()
    {
        var a = await UserWith("surveillance.incidents:open", "surveillance.incidents:note", "surveillance.incidents:close");
        var checkers = new List<HttpClient>();
        for (var i = 0; i < 4; i++)
        {
            checkers.Add(await UserWith("surveillance.incidents:approve_close"));
        }

        var id = Guid.NewGuid();
        var opens = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => a.PostAsJsonAsync("/api/v1/audit/incidents", Body(id))));
        Assert.Contains(opens, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(opens, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/notes", new { noteId = Guid.NewGuid(), text = "kanıt", reasonCode = "SURV" });
        await a.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-requests", new { resolution = "ok", reasonCode = "SURV" });

        var results = await Task.WhenAll(checkers.Select(c => c.PostAsJsonAsync($"/api/v1/audit/incidents/{id}/close-decision", new { approve = true, reasonCode = "SURV" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        var report = await a.GetFromJsonAsync<JsonObject>($"/api/v1/audit/incidents/{id}");
        Assert.Equal(1, report!["timeline"]!.AsArray().Count(e => (string?)e!["kind"] == "Closed"));
    }

    [Fact]
    public async Task Tenant_scope_permissions_and_append_only_are_enforced()
    {
        var a = await UserWith("surveillance.incidents:open");
        var noPerm = await UserWith("cage.tito:view");
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await a.PostAsJsonAsync("/api/v1/audit/incidents", Body(id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.PostAsJsonAsync("/api/v1/audit/incidents", Body(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync("/api/v1/audit/incidents")).StatusCode);

        var otherTenant = api.ClientFor(ApiFactory.SuperAdmin, new TenantId(Guid.NewGuid()));
        Assert.NotEqual(HttpStatusCode.OK, (await otherTenant.GetAsync($"/api/v1/audit/incidents/{id}")).StatusCode);

        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        foreach (var sql in new[] { "DELETE FROM audit.incidents", "UPDATE audit.incident_events SET kind = 'x'", "DELETE FROM audit.incident_events", "UPDATE audit.incidents SET title = 'x'" })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        }
    }
}
