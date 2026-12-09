using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Operations;
using Sgt.Modules.Hotel.Application.Reservations;

namespace Sgt.Api.Tests;

/// <summary>Kat hizmetleri, bakım, SPA/toplantı (Spec 043): gerçek host + PostgreSQL.</summary>
[Collection("Hotel")]
public sealed class HotelOperationsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    private static readonly string[] DeskExtra =
        ["hotel.housekeeping:update", "hotel.housekeeping:inspect", "hotel.maintenance:create", "hotel.maintenance:update", "hotel.services:define", "hotel.services:book", "hotel.services:complete", "hotel.folios:post"];

    [Fact]
    public async Task Housekeeping_flow_needs_order_and_a_different_inspector()
    {
        var s = await _h.NewStaff(DeskExtra, ["hotel.housekeeping:inspect"]);
        var (_, rooms) = await _h.Inventory(s.Admin, 1);
        var room = rooms[0].Id;
        await _h.Execute($"UPDATE hotel.rooms SET status = 'Dirty' WHERE id = '{room}'");

        Assert.Equal(HttpStatusCode.Conflict, (await Hk(s.Desk, room, "finish")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Hk(s.Desk, room, "start")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Hk(s.Desk, room, "start")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Hk(s.Desk, room, "finish")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Hk(s.Desk, room, "inspect")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Hk(s.Manager, room, "inspect")).StatusCode);
        Assert.Equal("Inspected", await _h.Text($"SELECT status FROM hotel.rooms WHERE id = '{room}'"));
        Assert.Equal(HttpStatusCode.Forbidden, (await Hk(s.Admin, room, "start")).StatusCode);
        Assert.True(await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%HotelChangedV1%' AND payload::text LIKE '%{room}%'") >= 3);
    }

    [Fact]
    public async Task Maintenance_out_of_order_closes_room_blocks_checkin_and_resolves_back()
    {
        var s = await _h.NewStaff(DeskExtra);
        var (type, rooms) = await _h.Inventory(s.Admin, 2);
        var a = rooms[0].Id;
        var b = rooms[1].Id;

        // dolu oda hizmet dışı yapılamaz
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 1, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = a, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Maintenance(s.Desk, Guid.NewGuid(), a, true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/maintenance", new { requestId = Guid.NewGuid(), description = "x", priority = "Low", outOfOrder = false, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/maintenance", new { requestId = Guid.NewGuid(), areaLabel = "Lobi", description = "x", priority = "Low", outOfOrder = true, reasonCode = "HOTEL" })).StatusCode);

        var res2 = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res2, 0, 1, await HotelTestSupport.Guest(s.Desk))).StatusCode);

        // boş oda kapanır, müsaitlikten düşer, girişe kapalıdır
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Maintenance(s.Desk, one, b, true)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Maintenance(s.Desk, one, b, true)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Maintenance(s.Desk, two, b, true)).StatusCode);
        Assert.Equal("OutOfOrder", await _h.Text($"SELECT status FROM hotel.rooms WHERE id = '{b}'"));
        var free = await s.Desk.GetFromJsonAsync<AvailabilityView>($"/api/v1/hotel/availability?roomTypeId={type}&from={HotelTestSupport.Day(5)}&to={HotelTestSupport.Day(6)}");
        Assert.Equal(1, free!.SellableRooms);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res2}/check-in", new { roomId = b, reasonCode = "HOTEL" })).StatusCode);

        // çözüm: başka açık talep varken oda kapalı kalır
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/maintenance/{one}/start", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/maintenance/{one}/resolve", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/maintenance/{one}/resolve", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal("OutOfOrder", await _h.Text($"SELECT status FROM hotel.rooms WHERE id = '{b}'"));
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/maintenance/{two}/resolve", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal("Dirty", await _h.Text($"SELECT status FROM hotel.rooms WHERE id = '{b}'"));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/maintenance/{two}/start", new { reasonCode = "HOTEL" })).StatusCode);
        var page = await s.Desk.GetFromJsonAsync<MaintenancePage>("/api/v1/hotel/maintenance?status=Resolved&take=1");
        Assert.Single(page!.Items);

        await _h.AssertRejected($"DELETE FROM hotel.maintenance_requests WHERE id = '{one}'");
        await _h.AssertRejected($"UPDATE hotel.maintenance_requests SET description = 'y' WHERE id = '{two}'");
    }

    [Fact]
    public async Task Service_booking_prices_by_hour_blocks_overlap_and_posts_to_folio_once()
    {
        var s = await _h.NewStaff(DeskExtra);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var resource = Guid.NewGuid();
        var code = $"S{Guid.NewGuid():N}"[..10];
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/service-resources", new { resourceId = resource, code, name = "SPA", kind = "Spa", currency = "EUR", hourlyRate = 60m, taxRatePercent = 10m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/service-resources", new { resourceId = Guid.NewGuid(), code, name = "SPA2", kind = "Spa", currency = "EUR", hourlyRate = 60m, taxRatePercent = 10m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/service-resources", new { resourceId = Guid.NewGuid(), code = "BAD1", name = "x", kind = "Pool", currency = "EUR", hourlyRate = 60m, taxRatePercent = 10m, reasonCode = "HOTEL" })).StatusCode);

        var start = DateTimeOffset.UtcNow.AddDays(3);
        var booking = Guid.NewGuid();
        var first = await Book(s.Desk, booking, resource, start, start.AddMinutes(90));
        Assert.True(first.StatusCode == HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, (await Book(s.Desk, booking, resource, start, start.AddMinutes(90))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Book(s.Desk, booking, resource, start, start.AddMinutes(60))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Book(s.Desk, Guid.NewGuid(), resource, start.AddMinutes(60), start.AddMinutes(120))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Book(s.Desk, Guid.NewGuid(), resource, start.AddMinutes(90), start.AddMinutes(120))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Book(s.Desk, Guid.NewGuid(), resource, DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Book(s.Desk, Guid.NewGuid(), resource, start.AddDays(1), start.AddDays(1).AddHours(13))).StatusCode);
        Assert.Equal(90m, Convert.ToDecimal(await _h.Text($"SELECT price FROM hotel.service_bookings WHERE id = '{booking}'"), CultureInfo.InvariantCulture));

        // eşzamanlı aynı saat: yalnız biri kazanır
        var slot = start.AddDays(1);
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Book(s.Desk, Guid.NewGuid(), resource, slot, slot.AddHours(1))));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        // iptal: başlangıçtan önce; sonra tamamlanamaz
        Assert.Equal(HttpStatusCode.NoContent, (await Transition(s.Desk, booking, "cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Transition(s.Desk, booking, "cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Transition(s.Desk, booking, "complete")).StatusCode);
        var again = await Book(s.Desk, Guid.NewGuid(), resource, start, start.AddMinutes(90));
        Assert.True(again.StatusCode == HttpStatusCode.Created, await again.Content.ReadAsStringAsync() + await _h.Text($"SELECT string_agg(status || start_at::text, ';') FROM hotel.service_bookings WHERE resource_id = '{resource}'"));

        // geçmişte başlamış bir hizmet (SQL ile) tamamlanınca folioya bir kez yazılır
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 2, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var past = Guid.NewGuid();
        await _h.Execute(
            $"INSERT INTO hotel.service_bookings (tenant_id, id, resource_id, kind, start_at, end_at, reservation_id, currency, price, tax_rate_percent, status, created_by, touch) " +
            $"VALUES ('{ApiFactory.Tenant.Value}', '{past}', '{resource}', 'Spa', now() - interval '3 hours', now() - interval '2 hours', '{res}', 'EUR', 60, 10, 'Booked', '{Guid.NewGuid()}', 0)");
        await _h.AssertRejected(
            $"INSERT INTO hotel.service_bookings (tenant_id, id, resource_id, kind, start_at, end_at, currency, price, tax_rate_percent, status, created_by, touch) " +
            $"VALUES ('{ApiFactory.Tenant.Value}', '{Guid.NewGuid()}', '{resource}', 'Spa', now() - interval '150 minutes', now() - interval '140 minutes', 'EUR', 10, 10, 'Booked', '{Guid.NewGuid()}', 0)");
        Assert.Equal(HttpStatusCode.Conflict, (await Transition(s.Desk, past, "cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Transition(s.Desk, past, "complete")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Transition(s.Desk, past, "complete")).StatusCode);
        var folio = await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}");
        var entry = Assert.Single(folio!.Entries);
        Assert.Equal("Spa", entry.Kind);
        Assert.Equal(60m, entry.Amount);
        Assert.Equal(5.45m, entry.Tax);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE source_id = '{past}'"));

        var list = await s.Desk.GetFromJsonAsync<ServiceBookingPage>($"/api/v1/hotel/service-bookings?resourceId={resource}&take=2");
        Assert.Equal(2, list!.Items.Count);
        Assert.NotNull(list.NextBeforeId);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.GetAsync("/api/v1/hotel/service-bookings?from=2026-01-01T00:00:00Z&to=2028-01-01T00:00:00Z")).StatusCode);
        await _h.AssertRejected($"UPDATE hotel.service_bookings SET price = 1 WHERE id = '{booking}'");
        await _h.AssertRejected($"DELETE FROM hotel.service_bookings WHERE id = '{booking}'");
        await _h.AssertRejected($"UPDATE hotel.service_resources SET hourly_rate = 1 WHERE id = '{resource}'");
    }

    [Fact]
    public async Task Service_staff_without_folio_permission_cannot_charge_a_stay()
    {
        var s = await _h.NewStaff([.. DeskExtra.Where(x => x != "hotel.folios:post")]);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var resource = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/service-resources", new { resourceId = resource, code = $"S{Guid.NewGuid():N}"[..10], name = "SPA", kind = "Spa", currency = "EUR", hourlyRate = 60m, taxRatePercent = 10m, reasonCode = "HOTEL" })).StatusCode);
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 1, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var linked = await s.Desk.PostAsJsonAsync("/api/v1/hotel/service-bookings", new { bookingId = Guid.NewGuid(), resourceId = resource, start, end = start.AddHours(1), reservationId = res, reasonCode = "HOTEL" });
        Assert.Equal(HttpStatusCode.Forbidden, linked.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Book(s.Desk, Guid.NewGuid(), resource, start, start.AddHours(1))).StatusCode);

        // folio yetkisiz personel, rezervasyonlu geçmiş hizmeti de tamamlayamaz
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var past = Guid.NewGuid();
        await _h.Execute(
            $"INSERT INTO hotel.service_bookings (tenant_id, id, resource_id, kind, start_at, end_at, reservation_id, currency, price, tax_rate_percent, status, created_by, touch) " +
            $"VALUES ('{ApiFactory.Tenant.Value}', '{past}', '{resource}', 'Spa', now() - interval '3 hours', now() - interval '2 hours', '{res}', 'EUR', 60, 10, 'Booked', '{Guid.NewGuid()}', 0)");
        Assert.Equal(HttpStatusCode.Forbidden, (await Transition(s.Desk, past, "complete")).StatusCode);
        Assert.Equal(0, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE source_id = '{past}'"));
        Assert.Equal("Booked", await _h.Text($"SELECT status FROM hotel.service_bookings WHERE id = '{past}'"));
    }

    private static Task<HttpResponseMessage> Hk(HttpClient c, Guid room, string action) =>
        c.PostAsJsonAsync($"/api/v1/hotel/rooms/{room}/housekeeping/{action}", new { reasonCode = "HOTEL" });

    private static Task<HttpResponseMessage> Maintenance(HttpClient c, Guid id, Guid room, bool outOfOrder) =>
        c.PostAsJsonAsync("/api/v1/hotel/maintenance", new { requestId = id, roomId = room, description = "Klima arızası", priority = "High", outOfOrder, reasonCode = "HOTEL" });

    private static Task<HttpResponseMessage> Book(HttpClient c, Guid id, Guid resource, DateTimeOffset start, DateTimeOffset end) =>
        c.PostAsJsonAsync("/api/v1/hotel/service-bookings", new { bookingId = id, resourceId = resource, start, end, reasonCode = "HOTEL" });

    private static Task<HttpResponseMessage> Transition(HttpClient c, Guid booking, string action) =>
        c.PostAsJsonAsync($"/api/v1/hotel/service-bookings/{booking}/{action}", new { reasonCode = "HOTEL" });
}
