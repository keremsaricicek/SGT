using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Reservations;

namespace Sgt.Api.Tests;

/// <summary>Otel oda tipi, oda, misafir, rezervasyon, giriş (Spec 041): gerçek host + PostgreSQL.</summary>
[Collection("Hotel")]
public sealed class HotelReservationApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    [Fact]
    public async Task Inventory_guest_reservation_checkin_flow_with_overbooking_guard_and_db_guards()
    {
        var s = await _h.NewStaff();
        var (type, rooms) = await _h.Inventory(s.Admin, 2);

        // tanım doğrulama ve çakışma
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Admin.PostAsJsonAsync("/api/v1/hotel/room-types", new { roomTypeId = Guid.NewGuid(), code = "BAD", name = "x", maxOccupancy = 2, currency = "EUR", nightlyRate = 0m, taxRatePercent = 10m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PostAsJsonAsync("/api/v1/hotel/rooms", new { roomId = Guid.NewGuid(), number = rooms[0].Number, floor = 1, roomTypeId = type, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/rooms", new { roomId = Guid.NewGuid(), number = "ZZ9", floor = 1, roomTypeId = type, reasonCode = "HOTEL" })).StatusCode);

        // misafir: kişisel veri şifreli, görünümde yalnız son 4 hane, belge tekilliği
        var document = $"AB{Guid.NewGuid():N}"[..10];
        var guest = await HotelTestSupport.Guest(s.Desk, document, "+90 555 777 88 99");
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/guests", new { guestId = Guid.NewGuid(), firstName = "Başka", lastName = "Kişi", nationality = "TR", documentType = "Passport", documentNumber = document, reasonCode = "HOTEL" })).StatusCode);
        var stored = await _h.Text($"SELECT document_cipher || '|' || coalesce(phone_cipher, '') FROM hotel.guests WHERE id = '{guest}'");
        Assert.DoesNotContain(document, stored, StringComparison.Ordinal);
        Assert.DoesNotContain("777", stored, StringComparison.Ordinal);
        var view = await s.Desk.GetFromJsonAsync<GuestView>($"/api/v1/hotel/guests/{guest}");
        Assert.Equal(document[^4..], view!.DocumentLast4);
        var found = await s.Desk.GetFromJsonAsync<GuestPage>($"/api/v1/hotel/guests?term={document}");
        Assert.Contains(found!.Items, g => g.Id == guest);
        Assert.Contains((await s.Desk.GetFromJsonAsync<GuestPage>("/api/v1/hotel/guests?term=Kon&limit=100"))!.Items, g => g.Id == guest);

        // rezervasyon: idempotent, aşırı satış yok
        var r1 = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, r1, 0, 2, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, r1, 0, 2, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await HotelTestSupport.Reserve(s.Desk, type, r1, 0, 3, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, Guid.NewGuid(), 0, 1)).StatusCode);
        var overbooked = await HotelTestSupport.Reserve(s.Desk, type, Guid.NewGuid(), 0, 1);
        Assert.Equal(HttpStatusCode.Conflict, overbooked.StatusCode);
        Assert.Equal("Hotel.NoAvailability", (await overbooked.Content.ReadFromJsonAsync<Problem>())!.Code);
        var free = await s.Desk.GetFromJsonAsync<AvailabilityView>($"/api/v1/hotel/availability?roomTypeId={type}&from={HotelTestSupport.Day(0)}&to={HotelTestSupport.Day(1)}");
        Assert.Equal(0, free!.MinFree);
        Assert.Equal(HttpStatusCode.BadRequest, (await HotelTestSupport.Reserve(s.Desk, type, Guid.NewGuid(), -2, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.GetAsync($"/api/v1/hotel/availability?roomTypeId={type}&from=2026-12-05&to=2026-12-05")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.GetAsync($"/api/v1/hotel/availability?roomTypeId={type}&from=0001-01-01&to=9999-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.GetAsync($"/api/v1/hotel/availability?roomTypeId={type}&from=9999-12-31&to=9999-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.GetAsync("/api/v1/hotel/reservations?arrivalFrom=2026-01-01&arrivalTo=2028-01-01")).StatusCode);

        var reservation = await s.Desk.GetFromJsonAsync<ReservationView>($"/api/v1/hotel/reservations/{r1}");
        Assert.Equal("Approved", reservation!.Status);
        Assert.Equal(100m, reservation.NightlyRate);
        Assert.Single((await s.Desk.GetFromJsonAsync<ReservationPage>("/api/v1/hotel/reservations?take=1"))!.Items);

        // giriş: kirli oda reddedilir, temiz oda kabul, ikinci giriş aynı odaya reddedilir
        await _h.Execute($"UPDATE hotel.rooms SET status = 'Dirty' WHERE id = '{rooms[0].Id}'");
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{r1}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        await _h.Execute($"UPDATE hotel.rooms SET status = 'Clean' WHERE id = '{rooms[0].Id}'");
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{r1}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{r1}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{r1}/cancel", new { reasonCode = "HOTEL" })).StatusCode);

        // olaylar (denetim): kişisel veri içermez
        Assert.True(await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%HotelReservationChangedV1%' AND payload::text LIKE '%{r1}%'") >= 2);
        Assert.Equal(0, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE payload::text LIKE '%{document}%'"));

        // DB korumaları
        await _h.AssertRejected($"UPDATE hotel.room_types SET nightly_rate = 1 WHERE id = '{type}'");
        await _h.AssertRejected($"DELETE FROM hotel.reservations WHERE id = '{r1}'");
        await _h.AssertRejected($"UPDATE hotel.reservations SET nightly_rate = 1 WHERE id = '{r1}'");
        await _h.AssertRejected($"UPDATE hotel.reservations SET status = 'Approved' WHERE id = '{r1}'");
        await _h.AssertRejected($"UPDATE hotel.reservations SET status = 'CheckedIn', room_id = '{rooms[0].Id}' WHERE status = 'Approved' AND id <> '{r1}' AND room_type_id = '{type}'");
        await _h.AssertRejected($"UPDATE hotel.reservations SET departure = arrival WHERE id = '{r1}'");
    }

    [Fact]
    public async Task Concurrent_reservations_for_last_room_only_one_wins()
    {
        var s = await _h.NewStaff();
        var (type, _) = await _h.Inventory(s.Admin, 1);
        var tasks = Enumerable.Range(0, 6).Select(_ => HotelTestSupport.Reserve(s.Desk, type, Guid.NewGuid(), 10, 2)).ToArray();
        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Cancel_and_no_show_and_decision_authorization()
    {
        var s = await _h.NewStaff();
        var (type, _) = await _h.Inventory(s.Admin, 1);
        var id = Guid.NewGuid();
        await HotelTestSupport.Reserve(s.Desk, type, id, 3, 1);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{id}/no-show", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{id}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{id}/cancel", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{id}/cancel", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{id}/cancel", new { reasonCode = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Desk.GetAsync($"/api/v1/hotel/reservations/{Guid.NewGuid()}")).StatusCode);
    }

    private sealed record Problem(string Code);
}
