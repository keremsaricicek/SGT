using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.Configuration.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Spec 072: ortak kod listeleri; yetki, idempotency, tenant kapsamı ve eşzamanlı çift tanım gerçek PostgreSQL'de.</summary>
public sealed class CodeListApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    private static string Code() => $"C{Guid.NewGuid():N}"[..10].ToUpperInvariant();

    [Fact]
    public async Task Define_edit_deactivate_flow_is_permissioned_idempotent_and_tenant_scoped()
    {
        var editor = await UserWith("admin.code_lists:define", "admin.code_lists:edit", "admin.code_lists:deactivate", "admin.code_lists:view");
        var viewer = await UserWith("admin.code_lists:view");
        var code = Code();
        var body = new { code, nameTr = "Ödeme", nameEn = "Payment", sortOrder = 5, reasonCode = "SETUP" };

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/v1/configuration/code-lists/PAYMENT_METHOD/entries", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await editor.PostAsJsonAsync("/api/v1/configuration/code-lists/PAYMENT_METHOD/entries", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await editor.PostAsJsonAsync("/api/v1/configuration/code-lists/PAYMENT_METHOD/entries", body)).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PostAsJsonAsync("/api/v1/configuration/code-lists/PAYMENT_METHOD/entries", body with { nameTr = "Farklı" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostAsJsonAsync("/api/v1/configuration/code-lists/NOPE/entries", body)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await editor.PutAsJsonAsync($"/api/v1/configuration/code-lists/PAYMENT_METHOD/entries/{code}", new { nameTr = "Ödeme 2", nameEn = "Payment 2", sortOrder = 6, reasonCode = "FIX" })).StatusCode);
        var list = await viewer.GetFromJsonAsync<List<CodeListEntryDto>>("/api/v1/configuration/code-lists/PAYMENT_METHOD");
        Assert.Equal("Ödeme 2", list!.Single(e => e.Code == code).NameTr);

        Assert.Equal(HttpStatusCode.NoContent, (await editor.PostAsJsonAsync($"/api/v1/configuration/code-lists/PAYMENT_METHOD/entries/{code}/deactivate", new { reasonCode = "OFF" })).StatusCode);
        Assert.DoesNotContain(await viewer.GetFromJsonAsync<List<CodeListEntryDto>>("/api/v1/configuration/code-lists/PAYMENT_METHOD") ?? [], e => e.Code == code);
        Assert.Contains(await viewer.GetFromJsonAsync<List<CodeListEntryDto>>("/api/v1/configuration/code-lists/PAYMENT_METHOD?includeInactive=true") ?? [], e => e.Code == code && !e.IsActive);

        // başka tenant bu kodu görmez / düzenleyemez
        var otherTenant = Guid.NewGuid();
        var other = api.ClientFor(ApiFactory.SuperAdmin, new TenantId(otherTenant));
        var foreign = (await other.PutAsJsonAsync($"/api/v1/configuration/code-lists/PAYMENT_METHOD/entries/{code}", new { nameTr = "x", nameEn = "y", sortOrder = 1, reasonCode = "FIX" })).StatusCode;
        Assert.True(foreign is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, foreign.ToString());
    }

    [Fact]
    public async Task Parallel_definitions_of_the_same_code_leave_one_row_and_no_server_error()
    {
        var editor = await UserWith("admin.code_lists:define", "admin.code_lists:view");
        var code = Code();
        var tasks = Enumerable.Range(0, 6).Select(i => editor.PostAsJsonAsync("/api/v1/configuration/code-lists/DOCUMENT_TYPE/entries", new { code, nameTr = $"Ad {i}", nameEn = $"Name {i}", sortOrder = 1, reasonCode = "SETUP" })).ToList();

        var responses = await Task.WhenAll(tasks);

        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single((await editor.GetFromJsonAsync<List<CodeListEntryDto>>("/api/v1/configuration/code-lists/DOCUMENT_TYPE"))!, e => e.Code == code);
    }
}
