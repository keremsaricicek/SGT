using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Application.Casino;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Contracts;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Api.Tests;

/// <summary>Otel ↔ casino (Spec 044): oyuncu-misafir bağı, casino talebi, comp oda hakkı, F&amp;B oda hesabı, konaklama sorgusu.</summary>
[Collection("Hotel")]
public sealed class HotelCasinoApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    private static readonly string[] DeskExtra = ["hotel.casino:link", "hotel.folios:post", "hotel.folios:post_nights", "hotel.payments:take", "hotel.folios:assign_unmatched", "hotel.folios:reject_unmatched"];

    private sealed record PlayerRegistered(Guid PlayerId);

    private sealed record Problem(string Code);

    private async Task<Guid> Player()
    {
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), ApiFactory.SuperAdmin, ["player.profile:create", "player.restrictions:add"]);
        return await RegisterPlayer();
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, string> Documents = new();

    private async Task<Guid> RegisterPlayer()
    {
        var document = $"H{Guid.NewGuid():N}"[..12];
        var id = (await (await api.ClientFor(ApiFactory.SuperAdmin).PostAsJsonAsync("/api/v1/players", new
        {
            firstName = "Otel", lastName = "Oyuncu", birthDate = "1985-01-01", nationality = "TR", documentType = "NationalId",
            documentNumber = document, reasonCode = "NEW_PLAYER",
        })).Content.ReadFromJsonAsync<PlayerRegistered>())!.PlayerId;
        Documents[id] = document;
        return id;
    }

    /// <summary>Oyuncuyla aynı belgeyi taşıyan misafir (kimlik doğrulaması geçer).</summary>
    private static Task<Guid> GuestOf(HttpClient desk, Guid player) => HotelTestSupport.Guest(desk, Documents[player]);

    private static AuditContext FbAudit() => new(UserId.New(), "FB-1", ReasonCode.Of("FB"), Guid.NewGuid());

    private async Task Deliver<TEvent, TConsumer>(TEvent e) where TEvent : IIntegrationEvent where TConsumer : class, IIntegrationEventHandler<TEvent>
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IIntegrationEventHandler<TEvent>>().OfType<TConsumer>().Single().Handle(e, CancellationToken.None);
    }

    private Task Comp(Guid player, Guid compId, decimal amount, string kind = "Room", string change = "Granted") =>
        Deliver<DirectCompChangedV1, RoomCompGrantedConsumer>(new DirectCompChangedV1(
            Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, FbAudit(), compId, player, change, kind, "EUR", amount, 38m, amount * 38m));

    private Task FbCharge(Guid payment, string room, decimal amount, string currency = "EUR") =>
        Deliver<FbRoomChargeRequestedV1, FbRoomChargeConsumer>(new FbRoomChargeRequestedV1(
            Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, ApiFactory.Tenant, FbAudit(), Guid.NewGuid(), payment, room, currency, amount));

    private static async Task<Guid> CasinoStay(HotelTestSupport.Staff s, Guid type, Guid room, Guid player, int nights = 1)
    {
        var res = Guid.NewGuid();
        var request = await s.Desk.PostAsJsonAsync("/api/v1/hotel/reservations/casino-request", new
        {
            reservationId = res, roomTypeId = type, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(nights), adults = 1, playerId = player, source = "CasinoHost", reasonCode = "HOTEL",
        });
        Assert.Equal(HttpStatusCode.Created, request.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Manager.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = room, reasonCode = "HOTEL" })).StatusCode);
        return res;
    }

    [Fact]
    public async Task Player_link_casino_request_approval_and_stay_query()
    {
        var s = await _h.NewStaff(DeskExtra);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var player = await Player();
        var guest = await GuestOf(s.Desk, player);

        Assert.Equal(HttpStatusCode.NotFound, (await Link(s.Desk, guest, Guid.NewGuid())).StatusCode);
        // başkasının oyuncusuna bağlanamaz: belge eşleşmesi şart
        var stranger = await HotelTestSupport.Guest(s.Desk);
        var denied = await Link(s.Desk, stranger, player);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("Hotel.PlayerDocumentMismatch", (await denied.Content.ReadFromJsonAsync<Problem>())!.Code);
        Assert.Equal(0, await _h.Count($"SELECT count(*) FROM hotel.guests WHERE id = '{stranger}' AND player_id IS NOT NULL"));
        Assert.Equal(HttpStatusCode.NoContent, (await Link(s.Desk, guest, player)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Link(s.Desk, guest, player)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Link(s.Manager, guest, player)).StatusCode);

        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/reservations/casino-request", new
        {
            reservationId = Guid.NewGuid(), roomTypeId = type, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(1), adults = 1, playerId = player, source = "FrontDesk", reasonCode = "HOTEL",
        })).StatusCode);
        var body = new { reservationId = res, roomTypeId = type, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(1), adults = 1, playerId = player, source = "CasinoHost", reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/reservations/casino-request", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/reservations/casino-request", body)).StatusCode);
        Assert.Equal("Requested", (await s.Desk.GetFromJsonAsync<ReservationView>($"/api/v1/hotel/reservations/{res}"))!.Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Manager.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        var approved = await s.Desk.GetFromJsonAsync<ReservationView>($"/api/v1/hotel/reservations/{res}");
        Assert.Equal(guest, approved!.GuestId);
        Assert.Equal(player, approved.PlayerId);

        Assert.Null(await Stay(player));
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var stay = await Stay(player);
        Assert.Equal(rooms[0].Number, stay!.RoomNumber);
        Assert.Equal(res, stay.ReservationId);
        Assert.True(await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%HotelReservationChangedV1%' AND payload::text LIKE '%{player}%'") >= 2);

        // kısıtlı oyuncu için talep açılamaz
        var banned = await Player();
        Assert.Equal(HttpStatusCode.Created, (await api.ClientFor(ApiFactory.SuperAdmin).PostAsJsonAsync($"/api/v1/players/{banned}/restrictions", new { type = "Banned", reasonCode = "SECURITY" })).StatusCode);
        var refused = await s.Desk.PostAsJsonAsync("/api/v1/hotel/reservations/casino-request", new
        {
            reservationId = Guid.NewGuid(), roomTypeId = type, arrival = HotelTestSupport.Day(3), departure = HotelTestSupport.Day(4), adults = 1, playerId = banned, source = "Marketing", reasonCode = "HOTEL",
        });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("Hotel.PlayerRestricted", (await refused.Content.ReadFromJsonAsync<Problem>())!.Code);

        await _h.AssertRejected($"UPDATE hotel.guests SET player_id = '{player}' WHERE id <> '{guest}' AND tenant_id = '{ApiFactory.Tenant.Value}'");
    }

    [Fact]
    public async Task Room_comp_is_limited_by_grants_idempotent_and_serialized_per_player()
    {
        var s = await _h.NewStaff(DeskExtra);
        var (type, rooms) = await _h.Inventory(s.Admin, 2);
        var player = await Player();
        var guest = await GuestOf(s.Desk, player);
        Assert.Equal(HttpStatusCode.NoContent, (await Link(s.Desk, guest, player)).StatusCode); // misafir bağlıysa onayda atanır
        var res = await CasinoStay(s, type, rooms[0].Id, player, 3);
        Assert.Equal(HttpStatusCode.OK, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = Guid.NewGuid(), kind = "Other", amount = 500m, description = "Test", reasonCode = "HOTEL" })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await Pay(s.Desk, res, "Comp", 10m)).StatusCode);

        // resepsiyon rezervasyonu: misafirden kopyalanan oyuncu bağı comp için yetmez (yalnız onaylı casino talebi)
        var desk = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, desk, 0, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{desk}/guest", new { guestId = guest, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{desk}/check-in", new { roomId = rooms[1].Id, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(player, (await s.Desk.GetFromJsonAsync<ReservationView>($"/api/v1/hotel/reservations/{desk}"))!.PlayerId);
        Assert.Equal(HttpStatusCode.OK, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{desk}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        var viaGuest = await Pay(s.Desk, desk, "Comp", 10m);
        Assert.Equal(HttpStatusCode.Conflict, viaGuest.StatusCode);
        Assert.Equal("Hotel.CompNotFromCasinoRequest", (await viaGuest.Content.ReadFromJsonAsync<Problem>())!.Code);
        var comp = Guid.NewGuid();
        await Comp(player, Guid.NewGuid(), 999m, kind: "Food");
        await Comp(player, Guid.NewGuid(), 999m, change: "PendingApproval");
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(s.Desk, res, "Comp", 10m)).StatusCode);
        await Comp(player, comp, 100m);
        await Comp(player, comp, 100m);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.room_comp_grants WHERE comp_id = '{comp}'"));
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(s.Desk, res, "Comp", 150m)).StatusCode);

        // aynı oyuncuya eşzamanlı iki 70'lik comp: yalnız biri geçer
        var both = await Task.WhenAll(Pay(s.Desk, res, "Comp", 70m), Pay(s.Desk, res, "Comp", 70m));
        Assert.Equal(1, both.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(HttpStatusCode.OK, (await Pay(s.Desk, res, "Comp", 30m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(s.Desk, res, "Comp", 1m)).StatusCode);
        Assert.Equal(0, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%HotelPaymentReceivedV1%' AND payload::text LIKE '%Comp%'"));
    }

    [Fact]
    public async Task Fb_room_charge_posts_to_matching_stay_once_and_parks_unmatched()
    {
        var s = await _h.NewStaff(DeskExtra);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var player = await Player();
        await Link(s.Desk, await GuestOf(s.Desk, player), player);
        var res = await CasinoStay(s, type, rooms[0].Id, player);

        var payment = Guid.NewGuid();
        await FbCharge(payment, $" {rooms[0].Number.ToUpperInvariant()} ", 25m);
        await FbCharge(payment, rooms[0].Number, 25m);
        var folio = await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}");
        var entry = Assert.Single(folio!.Entries, e => e.Kind == "FoodBeverage");
        Assert.Equal(25m, entry.Amount);
        Assert.Equal(0m, entry.Tax);

        // eşleşmeyen: oda yok → bekler; atama ve ret
        var lost = Guid.NewGuid();
        await FbCharge(lost, "YOK-999", 10m);
        await FbCharge(lost, "YOK-999", 10m);
        var page = await s.Desk.GetFromJsonAsync<UnmatchedChargePage>("/api/v1/hotel/unmatched-charges?status=Pending&take=100");
        Assert.Single(page!.Items, i => i.PaymentId == lost);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{lost}/assign", new { reservationId = res, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{lost}/assign", new { reservationId = res, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{lost}/reject", new { note = "Yanlış", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(2, (await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}"))!.Entries.Count(e => e.Kind == "FoodBeverage"));

        var other = Guid.NewGuid();
        await FbCharge(other, "YOK-998", 5m);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{other}/reject", new { note = "", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{other}/reject", new { note = "Oda bulunamadı", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%FbRoomChargeRejectedV1%' AND payload::text LIKE '%{other}%'"));
        Assert.Equal(0, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%FbRoomChargeRejectedV1%' AND payload::text LIKE '%{lost}%'"));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{other}/assign", new { reservationId = res, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/unmatched-charges/{Guid.NewGuid()}/reject", new { note = "x", reasonCode = "HOTEL" })).StatusCode);

        // bozuk olay kaybolmaz: Rejected görünür
        var poison = Guid.NewGuid();
        await FbCharge(poison, rooms[0].Number, -5m, "ZZZ");
        Assert.Equal("Rejected", await _h.Text($"SELECT status FROM hotel.unmatched_room_charges WHERE payment_id = '{poison}'"));
        await _h.AssertRejected($"DELETE FROM hotel.unmatched_room_charges WHERE payment_id = '{lost}'");
        await _h.AssertRejected($"UPDATE hotel.unmatched_room_charges SET amount = 1 WHERE payment_id = '{other}'");
        await _h.AssertRejected($"UPDATE hotel.room_comp_grants SET amount = 1");
    }

    private async Task<HotelStayDto?> Stay(Guid player)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IHotelStayQuery>().CurrentStay(ApiFactory.Tenant, player, CancellationToken.None);
    }

    private static Task<HttpResponseMessage> Link(HttpClient c, Guid guest, Guid player) =>
        c.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/link-player", new { playerId = player, reasonCode = "HOTEL" });

    private static Task<HttpResponseMessage> Pay(HttpClient c, Guid res, string method, decimal amount) =>
        c.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/payments", new { paymentId = Guid.NewGuid(), method, amount, isDeposit = false, reasonCode = "HOTEL" });
}
