using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;

namespace Sgt.Api.Tests;

/// <summary>Spec 070: vardiya fişi yetkisi (kendi vardiyası ya da özet izni) ve makbuz sınırları.</summary>
public sealed class PrintingApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private sealed record IdResponse(Guid Id);

    private async Task<HttpClient> UserWith(params string[] permissions)
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, permissions);
        return api.ClientFor(user);
    }

    [Fact]
    public async Task Slip_is_printable_by_own_cashier_or_summary_viewer_only_and_pdf_is_returned()
    {
        var cashier = await UserWith("cage.shift:open", "cage.shift:print");
        var otherPrinter = await UserWith("cage.shift:print");
        var supervisor = await UserWith("cage.shift:print", "cage.summary:view");
        var opened = await cashier.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 1000m } }, reasonCode = "SHIFT_START" });
        var id = (await opened.Content.ReadFromJsonAsync<IdResponse>())!.Id;
        var url = $"/api/v1/cage/shifts/{id}/slip.pdf?lang=en";

        var own = await cashier.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal("application/pdf", own.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString((await own.Content.ReadAsByteArrayAsync())[..5]), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherPrinter.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await supervisor.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await supervisor.GetAsync($"/api/v1/cage/shifts/{Guid.NewGuid()}/slip.pdf")).StatusCode);
    }

    [Fact]
    public async Task Receipt_rejects_overlong_text_and_bad_amounts()
    {
        var user = await UserWith("cage.receipt:print");
        object Body(string payer, decimal amount) => new { receiptNo = "MK-1", payerName = payer, lines = new[] { new { description = "Çip", amount, currency = "TRY" } } };

        Assert.Equal(HttpStatusCode.OK, (await user.PostAsJsonAsync("/api/v1/cage/receipts.pdf", Body("Ayşe", 10m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/v1/cage/receipts.pdf", Body(new string('x', 101), 10m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/v1/cage/receipts.pdf", Body("A", 0m))).StatusCode);
    }
}
