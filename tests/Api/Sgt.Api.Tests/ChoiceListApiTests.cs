using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.Finance.Application.Cage;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Identity.Application.Licensing;
using Sgt.Modules.Identity.Application.Panel;
using Sgt.Modules.Loyalty.Application.Rules;

namespace Sgt.Api.Tests;

/// <summary>Web seçicilerinin ihtiyaç duyduğu liste uçları: kiracı kapsamlı, sayfalı, yalnız ad/kod döner.</summary>
public sealed class ChoiceListApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Reservations_can_be_filtered_by_player()
    {
        var h = new HotelTestSupport(api);
        var s = await h.NewStaff();
        var (type, rooms) = await h.Inventory(s.Admin, 1);
        Assert.Single(rooms);
        var root = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(root, "player.profile:create");
        var player = await NewPlayer(root);
        var other = await NewPlayer(root);
        var res = Guid.NewGuid();
        var create = await s.Desk.PostAsJsonAsync("/api/v1/hotel/reservations/casino-request", new
        {
            reservationId = res, roomTypeId = type, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(1), adults = 1, playerId = player, source = "CasinoHost", reasonCode = "HOTEL",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        await TestRoles.GrantTo(root, s.DeskUser, "hotel.reservations:view");

        var mine = await s.Desk.GetFromJsonAsync<ReservationPage>($"/api/v1/hotel/reservations?playerId={player}");
        var theirs = await s.Desk.GetFromJsonAsync<ReservationPage>($"/api/v1/hotel/reservations?playerId={other}");

        Assert.Equal(res, Assert.Single(mine!.Items).Id);
        Assert.Empty(theirs!.Items);
    }

    [Fact]
    public async Task Shift_list_is_paged_filtered_and_permissioned()
    {
        var admin = api.ClientFor(ApiFactory.SuperAdmin);
        var cashier = Guid.NewGuid();
        await api.AddUser(new(cashier));
        await TestRoles.GrantTo(admin, new(cashier), "cage.shift:open", "cage.shift:view");
        var root = api.ClientFor(new(cashier));
        var opened = await root.PostAsJsonAsync("/api/v1/cage/shifts", new { opening = new[] { new { instrument = "Cash", currency = "TRY", amount = 100m } }, reasonCode = "SHIFT_START" });
        Assert.Equal(HttpStatusCode.Created, opened.StatusCode);

        var open = await root.GetFromJsonAsync<ShiftListPage>("/api/v1/cage/shifts?take=1");
        var all = await root.GetFromJsonAsync<ShiftListPage>("/api/v1/cage/shifts?status=all&take=100");
        var bad = await root.GetAsync("/api/v1/cage/shifts?status=bogus");
        var nobody = Guid.NewGuid();
        await api.AddUser(new(nobody));
        var denied = await api.ClientFor(new(nobody)).GetAsync("/api/v1/cage/shifts");

        Assert.All(open!.Items, i => Assert.Null(i.ClosedAt));
        Assert.Single(open.Items);
        Assert.True(all!.Items.Count >= open.Items.Count);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Proposal_lists_show_pending_proposals_for_selection()
    {
        var root = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(root, "loyalty.rules:propose", "loyalty.comp:policy_propose", "loyalty.comp:view");
        var rule = Guid.NewGuid();
        var comp = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await root.PostAsJsonAsync("/api/v1/loyalty/rules/proposals", new
        {
            proposalId = rule, tryPerPoint = 100m, minRedeemPoints = 10L, maxRedeemPoints = 1000L, silverFrom = 500L, goldFrom = 2000L, platinumFrom = 9000L, expiryMonths = 12, reasonCode = "RULES",
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await root.PostAsJsonAsync("/api/v1/loyalty/comp-policy/proposals", new
        {
            proposalId = comp, maxPerComp = 500m, approvalThreshold = 200m, dailyUserLimit = 1000m, reasonCode = "POLICY",
        })).StatusCode);

        var rules = await root.GetFromJsonAsync<RuleProposalPage>("/api/v1/loyalty/rules/proposals");
        var policies = await root.GetFromJsonAsync<CompPolicyProposalPage>("/api/v1/loyalty/comp-policy/proposals?status=Pending");
        var bad = await root.GetAsync("/api/v1/loyalty/rules/proposals?status=zzz");

        Assert.Contains(rules!.Items, p => p.ProposalId == rule && p.Status == "Pending");
        Assert.Contains(policies!.Items, p => p.ProposalId == comp);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Hotel_tax_proposals_are_already_listed_by_settings_endpoint()
    {
        var root = api.ClientFor(ApiFactory.SuperAdmin);
        await TestRoles.Grant(root, "hotel.settings:view");
        var response = await root.GetAsync("/api/v1/hotel/settings/tax?limit=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task User_lookup_searches_by_name_or_code_with_cursor_and_hides_inactive()
    {
        var root = api.ClientFor(ApiFactory.SuperAdmin);
        var prefix = $"Ara{Guid.NewGuid():N}"[..10];
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var id = Guid.NewGuid();
            ids.Add(id);
            Assert.Equal(HttpStatusCode.NoContent, (await root.PostAsJsonAsync("/api/v1/identity/users", new { userId = id, displayName = $"{prefix} {i}", employeeCode = $"{prefix}-{i}", reasonCode = "HIRE" })).StatusCode);
        }

        await root.PostAsJsonAsync($"/api/v1/identity/users/{ids[2]}/deactivate", new { reasonCode = "LEFT_COMPANY" });

        var first = await root.GetFromJsonAsync<UserLookupPage>($"/api/v1/identity/users/lookup?q={prefix}&take=1");
        var second = await root.GetFromJsonAsync<UserLookupPage>(
            $"/api/v1/identity/users/lookup?q={prefix}&take=1&afterName={Uri.EscapeDataString(first!.NextAfterName!)}&afterId={first.NextAfterId}");
        var withInactive = await root.GetFromJsonAsync<UserLookupPage>($"/api/v1/identity/users/lookup?q={prefix.ToLowerInvariant()}&activeOnly=false");
        var byCode = await root.GetFromJsonAsync<UserLookupPage>($"/api/v1/identity/users/lookup?q={prefix}-1");

        Assert.Equal(ids[0], Assert.Single(first.Items).UserId);
        Assert.Equal(ids[1], Assert.Single(second!.Items).UserId);
        Assert.Null(second.NextAfterId);
        Assert.Equal(3, withInactive!.Items.Count);
        Assert.Equal(ids[1], Assert.Single(byCode!.Items).UserId);
    }

    [Fact]
    public async Task Licenses_endpoint_lists_licensed_products_for_current_tenant()
    {
        var licenses = await api.ClientFor(ApiFactory.SuperAdmin).GetFromJsonAsync<LicensesView>("/api/v1/identity/me/licenses");

        Assert.Contains("Core", licenses!.Products);
    }

    private static async Task<Guid> NewPlayer(HttpClient root)
    {
        var response = await root.PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Seçim", lastName = "Deneme", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = $"S{Guid.NewGuid():N}"[..12], reasonCode = "NEW_PLAYER",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;
    }
}
