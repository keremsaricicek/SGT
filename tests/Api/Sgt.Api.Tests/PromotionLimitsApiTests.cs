using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Loyalty.Application.Promotions;

namespace Sgt.Api.Tests;

/// <summary>Kupon verme günlük toplam/eşik kontrolleri paralel isteklerde aşılamaz (gerçek host + PostgreSQL advisory kilit).</summary>
public sealed class PromotionLimitsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Parallel_coupon_issues_by_the_same_giver_cannot_exceed_daily_limit_shared_with_comps()
    {
        var (host, manager) = await Staff();
        var promo = await NewPromo(host, manager, 400m);
        var player = await Register();
        // Doğrudan comp 9.000 (Pending sayılır) → kalan 1.000 → en çok 2 kupon (400+400).
        var comp = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", new { compId = Guid.NewGuid(), playerId = player, kind = "Room", amount = 4_000m, currency = "TRY", text = "Misafir ikramı", reasonCode = "COMP" });
        var comp2 = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", new { compId = Guid.NewGuid(), playerId = player, kind = "Room", amount = 4_000m, currency = "TRY", text = "Misafir ikramı", reasonCode = "COMP" });
        var comp3 = await host.PostAsJsonAsync("/api/v1/loyalty/direct-comps", new { compId = Guid.NewGuid(), playerId = player, kind = "Room", amount = 1_000m, currency = "TRY", text = "Misafir ikramı", reasonCode = "COMP" });
        Assert.All(new[] { comp, comp2, comp3 }, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
            await host.PostAsJsonAsync($"/api/v1/loyalty/promotions/{promo}/coupons", new { couponId = Guid.NewGuid(), playerId = await Register(), reasonCode = "PROMO" })));

        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    [Fact]
    public async Task Parallel_coupons_to_one_player_cannot_stay_under_the_approval_threshold_by_splitting()
    {
        var (host, manager) = await Staff();
        var promo = await NewPromo(host, manager, 400m, perPlayer: 10);
        var player = await Register();

        // Varsayılan eşik 1.000: 400 + 400 = 800 verilir, üçüncüsü toplamı 1.200 yapar → onay bekler.
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            host.PostAsJsonAsync($"/api/v1/loyalty/promotions/{promo}/coupons", new { couponId = Guid.NewGuid(), playerId = player, reasonCode = "PROMO" })));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var issued = (await Task.WhenAll(results.Select(r => r.Content.ReadFromJsonAsync<IssuedCoupon>()))).Select(c => c!.Status).ToList();
        Assert.Equal(2, issued.Count(s => s == "Issued"));
        Assert.Equal(4, issued.Count(s => s == "PendingApproval"));
    }

    private static async Task<Guid> NewPromo(HttpClient host, HttpClient manager, decimal value, int perPlayer = 100)
    {
        var id = Guid.NewGuid();
        var define = await host.PostAsJsonAsync("/api/v1/loyalty/promotions", new
        {
            promotionId = id, code = $"P{Guid.NewGuid():N}"[..12].ToUpperInvariant(), name = "Test", value, currency = "TRY", validUntil = DateTimeOffset.UtcNow.AddDays(5),
            totalLimit = 1000, perPlayerLimit = perPlayer, reasonCode = "PROMO",
        });
        Assert.Equal(HttpStatusCode.Created, define.StatusCode);
        var approve = await manager.PostAsJsonAsync($"/api/v1/loyalty/promotions/{id}/decision", new { approve = true, reasonCode = "PROMO" });
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);
        return id;
    }

    private async Task<(HttpClient Host, HttpClient Manager)> Staff()
    {
        var hostUser = UserId.New();
        var managerUser = UserId.New();
        await api.AddUser(hostUser);
        await api.AddUser(managerUser);
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.GrantTo(admin, hostUser, "loyalty.promotions:define", "loyalty.promotions:issue", "loyalty.promotions:view", "loyalty.comp:give", "loyalty.comp:view");
        await TestRoles.GrantTo(admin, managerUser, "loyalty.promotions:approve");
        return (api.ClientFor(hostUser), api.ClientFor(managerUser));
    }

    private async Task<Guid> Register()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(admin, "player.profile:create");
        var response = await admin.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Kupon", lastName = "Alan", birthDate = "1975-03-03", nationality = "TR", documentType = "NationalId",
            documentNumber = $"K{Guid.NewGuid():N}"[..11], reasonCode = "NEW_PLAYER",
        });
        return (await response.Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;
    }
}
