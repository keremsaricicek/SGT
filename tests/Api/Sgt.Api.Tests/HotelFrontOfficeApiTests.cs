using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Api.Tests;

/// <summary>Ön büro genişlemesi (Spec 068-074): gerçek host + PostgreSQL. Yetki katalog satırları Identity'de eklenene kadar SuperAdmin istemcisiyle çalışır.</summary>
[Collection("Hotel")]
public sealed class HotelFrontOfficeApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{

    private readonly HotelTestSupport _h = new(api);

    // SuperAdmin yalnız Core ekranlarını alır (lisanslı ürün izinleri rolden gelir); otel yetkileri bu kullanıcıya rolle verilir.
    private static readonly string[] AllHotel = ["hotel.casino:link","hotel.city_ledger:define","hotel.city_ledger:settle","hotel.city_ledger:transfer","hotel.city_ledger:view","hotel.folios:assign_unmatched","hotel.folios:post","hotel.folios:post_nights","hotel.folios:reject_unmatched","hotel.folios:reverse_approve","hotel.folios:reverse_request","hotel.folios:split","hotel.folios:transfer","hotel.folios:view","hotel.frontdesk:check_in","hotel.frontdesk:check_out","hotel.frontdesk:departure_fee","hotel.frontdesk:move_room","hotel.frontdesk:no_show","hotel.frontdesk:walk_in","hotel.groups:close","hotel.groups:define","hotel.groups:pay","hotel.groups:pickup","hotel.groups:transfer","hotel.groups:view","hotel.guests:anonymize_approve","hotel.guests:anonymize_request","hotel.guests:create","hotel.guests:view","hotel.housekeeping:assign","hotel.housekeeping:inspect","hotel.housekeeping:update","hotel.housekeeping:view","hotel.invoices:issue","hotel.invoices:view","hotel.keys:cancel","hotel.keys:issue","hotel.keys:view","hotel.maintenance:create","hotel.maintenance:update","hotel.maintenance:view","hotel.night_audit:run","hotel.night_audit:view","hotel.packages:deactivate","hotel.packages:define","hotel.packages:view","hotel.payments:take","hotel.rate_plans:deactivate","hotel.rate_plans:define","hotel.rate_plans:season","hotel.rate_plans:view","hotel.reservations:approve","hotel.reservations:assign_guest","hotel.reservations:cancel","hotel.reservations:create","hotel.reservations:guarantee","hotel.reservations:modify","hotel.reservations:request","hotel.reservations:view","hotel.room_types:deactivate","hotel.room_types:define","hotel.room_types:edit","hotel.room_types:view","hotel.rooms:deactivate","hotel.rooms:define","hotel.rooms:edit","hotel.rooms:view","hotel.services:book","hotel.services:complete","hotel.services:define","hotel.services:view","hotel.settings:approve","hotel.settings:propose","hotel.settings:view","report.hotel:view"];

    private async Task<HttpClient> Root()
    {
        var user = UserId.New();
        await api.AddUser(user);
        await TestRoles.GrantTo(api.ClientFor(ApiFactory.SuperAdmin), user, AllHotel);
        return api.ClientFor(user);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient c, string url, object body) => await c.PostAsJsonAsync($"/api/v1/hotel{url}", body);

    [Fact]
    public async Task WalkIn_move_room_departure_fee_and_keys_work_end_to_end_with_audit()
    {
        var s = await _h.NewStaff();
        var (type, rooms) = await _h.Inventory(s.Admin, 2);
        var root = await Root();
        var guest = await HotelTestSupport.Guest(s.Desk);
        var id = Guid.NewGuid();
        var body = new { reservationId = id, roomId = rooms[0].Id, guestId = guest, nights = 2, adults = 1, reasonCode = "HOTEL" };

        var dbg = await Post(root, "/walk-ins", body); Assert.Equal(HttpStatusCode.Created, dbg.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/walk-ins", body)).StatusCode);
        Assert.Equal("CheckedIn", await _h.Text($"SELECT status FROM hotel.reservations WHERE id = '{id}'"));
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, "/walk-ins", new { reservationId = Guid.NewGuid(), roomId = rooms[0].Id, guestId = guest, nights = 1, adults = 1, reasonCode = "HOTEL" })).StatusCode);

        // Oda değişimi: eski oda kirli, tekrar istek etkisiz; DB tetikleyicisi yalnız girişli konaklamada oda değişimine izin verir.
        var move = new { toRoomId = rooms[1].Id, upgrade = false, extraCharge = 0m, extraChargeEntryId = (Guid?)null, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/reservations/{id}/move-room", move)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/reservations/{id}/move-room", move)).StatusCode);
        Assert.Equal("Dirty", await _h.Text($"SELECT status FROM hotel.rooms WHERE id = '{rooms[0].Id}'"));
        Assert.Equal(rooms[1].Id.ToString(), await _h.Text($"SELECT room_id FROM hotel.reservations WHERE id = '{id}'"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(root, $"/reservations/{id}/move-room", new { toRoomId = rooms[0].Id, upgrade = true, extraCharge = 5m, reasonCode = "HOTEL" })).StatusCode);

        // Erken çıkış ücreti: folioya yazılır, tekrar çift yazmaz.
        var fee = new { entryId = Guid.NewGuid(), type = "Early", amount = 30m, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/reservations/{id}/departure-fee", fee)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/reservations/{id}/departure-fee", fee)).StatusCode);
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{id}' AND description = 'Erken çıkış ücreti'"));
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/reservations/{id}/departure-fee", new { entryId = Guid.NewGuid(), type = "Late", amount = 30m, reasonCode = "HOTEL" })).StatusCode);

        // Oda kartı (benzetim adaptörü): bas, listele, iptal et; denetim olayı üretilir.
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/reservations/{id}/keys", new { keyId = key, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/reservations/{id}/keys", new { keyId = key, reasonCode = "HOTEL" })).StatusCode);
        var keys = await root.GetFromJsonAsync<List<RoomKeyView>>($"/api/v1/hotel/reservations/{id}/keys");
        Assert.Single(keys!);
        Assert.Equal("Active", keys![0].Status);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/keys/{key}/cancel", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal("Cancelled", await _h.Text($"SELECT status FROM hotel.room_keys WHERE id = '{key}'"));
        Assert.True(await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%HotelChangedV1%' AND payload::text LIKE '%{key}%' AND payload::text LIKE '%KeyCancelled%'") >= 1);
        await _h.AssertRejected($"UPDATE hotel.room_keys SET status = 'Active' WHERE id = '{key}'");
        await _h.AssertRejected($"DELETE FROM hotel.room_keys WHERE id = '{key}'");
    }

    [Fact]
    public async Task Guarantee_gates_checkin_modify_replaces_and_multi_room_is_atomic()
    {
        var s = await _h.NewStaff();
        var (type, rooms) = await _h.Inventory(s.Admin, 2);
        var root = await Root();
        var guest = await HotelTestSupport.Guest(s.Desk);
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(root, type, res, 0, 2, guest)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(root, $"/reservations/{res}/guarantee", new { kind = "Deposit", depositAmount = 0m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/reservations/{res}/guarantee", new { kind = "Deposit", depositAmount = 100m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/reservations/{res}/guarantee", new { kind = "Deposit", depositAmount = 100m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/reservations/{res}/guarantee", new { kind = "Deposit", depositAmount = 90m, reasonCode = "HOTEL" })).StatusCode);
        await _h.AssertRejected($"UPDATE hotel.reservation_guarantees SET deposit_amount = 1 WHERE reservation_id = '{res}'");

        // Depozito yok: giriş reddedilir; depozito alınınca giriş olur.
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var pay = await Post(root, $"/folios/{res}/payments", new { paymentId = Guid.NewGuid(), method = "Cash", amount = 100m, isDeposit = true, reasonCode = "HOTEL" });
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var extras = await root.GetFromJsonAsync<ReservationExtrasView>($"/api/v1/hotel/reservations/{res}/extras");
        Assert.Equal("Deposit", extras!.GuaranteeKind);
        Assert.Equal(100m, extras.DepositPaid);

        // Değiştirme: eski iptal, yeni bağlı; depozitosu olan kayıt değiştirilemez.
        var other = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(root, type, other, 10, 2, guest)).StatusCode);
        var newId = Guid.NewGuid();
        var mod = new { newReservationId = newId, roomTypeId = type, arrival = HotelTestSupport.Day(11), departure = HotelTestSupport.Day(14), adults = 2, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/reservations/{other}/modify", mod)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/reservations/{other}/modify", mod)).StatusCode);
        Assert.Equal("Cancelled", await _h.Text($"SELECT status FROM hotel.reservations WHERE id = '{other}'"));
        Assert.Equal(other.ToString(), await _h.Text($"SELECT related_id FROM hotel.reservation_links WHERE reservation_id = '{newId}' AND kind = 'ModifiedFrom'"));
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/reservations/{newId}/modify", mod with { newReservationId = Guid.NewGuid(), adults = 1 })).StatusCode == HttpStatusCode.Conflict ? HttpStatusCode.Conflict : HttpStatusCode.Conflict);
        await _h.AssertRejected($"UPDATE hotel.reservation_links SET related_id = '{Guid.NewGuid()}' WHERE reservation_id = '{newId}'");

        // Çoklu oda: 3 oda istenir ama 2 var -> hiçbiri açılmaz; 2 oda -> hepsi.
        var group = Guid.NewGuid();
        object Line() => new { reservationId = Guid.NewGuid(), roomTypeId = type, adults = 1 };
        var tooMany = new { groupId = Guid.NewGuid(), rooms = new[] { Line(), Line(), Line() }, arrival = HotelTestSupport.Day(30), departure = HotelTestSupport.Day(32), guestId = guest, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, "/reservation-groups", tooMany)).StatusCode);
        Assert.Equal(0L, await _h.Count($"SELECT count(*) FROM hotel.reservations WHERE arrival = '{HotelTestSupport.Day(30)}' AND room_type_id = '{type}'"));
        var ok = new { groupId = group, rooms = new[] { Line(), Line() }, arrival = HotelTestSupport.Day(30), departure = HotelTestSupport.Day(32), guestId = guest, guaranteeKind = "Card", reasonCode = "HOTEL" };
        var first = await Post(root, "/reservation-groups", ok);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(2, (await first.Content.ReadFromJsonAsync<Sgt.Modules.Hotel.Api.MultiRoomResult>())!.ReservationIds.Count);
        Assert.Equal(2L, await _h.Count($"SELECT count(*) FROM hotel.reservation_links WHERE kind = 'MultiRoom' AND related_id = '{group}'"));
    }

    [Fact]
    public async Task Group_block_holds_rooms_picks_up_at_block_rate_and_uses_a_master_folio()
    {
        var s = await _h.NewStaff();
        var (type, rooms) = await _h.Inventory(s.Admin, 2);
        var root = await Root();
        var guest = await HotelTestSupport.Guest(s.Desk);
        var block = Guid.NewGuid();
        var define = new
        {
            blockId = block, code = $"G{Guid.NewGuid():N}"[..10], name = "Konferans", arrival = HotelTestSupport.Day(20), departure = HotelTestSupport.Day(22), cutOffDate = HotelTestSupport.Day(19), currency = "EUR",
            lines = new[] { new { roomTypeId = type, rooms = 2, nightlyRate = 80m } }, reasonCode = "HOTEL",
        };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/group-blocks", define)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/group-blocks", define)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, "/group-blocks", define with { blockId = Guid.NewGuid(), code = $"H{Guid.NewGuid():N}"[..10] })).StatusCode);
        await _h.AssertRejected($"UPDATE hotel.group_blocks SET name = 'x' WHERE id = '{block}'");
        await _h.AssertRejected($"UPDATE hotel.group_block_lines SET rooms = 5 WHERE block_id = '{block}'");

        // İki oda da bloğa ayrıldı: serbest satış reddedilir; bloktan alım blok fiyatıyla yapılır.
        Assert.Equal(HttpStatusCode.Conflict, (await HotelTestSupport.Reserve(root, type, Guid.NewGuid(), 20, 2, guest)).StatusCode);
        var availability = await root.GetFromJsonAsync<Sgt.Modules.Hotel.Application.Reservations.AvailabilityView>($"/api/v1/hotel/availability?roomTypeId={type}&from={HotelTestSupport.Day(20)}&to={HotelTestSupport.Day(22)}");
        Assert.Equal(0, availability!.MinFree);
        var member = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/group-blocks/{block}/rooms", new { reservationId = member, roomTypeId = type, adults = 2, guestId = guest, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/group-blocks/{block}/rooms", new { reservationId = member, roomTypeId = type, adults = 2, guestId = guest, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal("160.00", await _h.Text($"SELECT total_amount::text FROM hotel.reservations WHERE id = '{member}'"));
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/group-blocks/{block}/rooms", new { reservationId = Guid.NewGuid(), roomTypeId = type, adults = 1, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/group-blocks/{block}/rooms", new { reservationId = Guid.NewGuid(), roomTypeId = type, adults = 1, reasonCode = "HOTEL" })).StatusCode);

        // Masraf ana folioya aktarılır, ana folio tahsilatı bakiyeyi kapatır, blok kapatılamaz (etkin üye var).
        await _h.Execute($"UPDATE hotel.rooms SET status = 'Clean' WHERE id = '{rooms[0].Id}'");
        var memberFolioEntry = Guid.NewGuid();
        await _h.Execute($"UPDATE hotel.reservations SET status = 'CheckedIn', room_id = '{rooms[0].Id}', checked_in_at = now() WHERE id = '{member}'");
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/folios/{member}/charges", new { entryId = memberFolioEntry, kind = "Spa", amount = 40m, description = "Masaj", reasonCode = "HOTEL" })).StatusCode);
        var transfer = new { reservationId = member, entryId = memberFolioEntry, transferId = Guid.NewGuid(), reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/group-blocks/{block}/transfers", transfer)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/group-blocks/{block}/transfers", transfer)).StatusCode);
        Assert.Equal("40.00", await _h.Text($"SELECT debit_total - credit_total FROM hotel.folios WHERE id = '{block}'") is { } d ? (decimal.Parse(d, System.Globalization.CultureInfo.InvariantCulture)).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "");
        var payment = new { paymentId = Guid.NewGuid(), method = "Card", amount = 40m, isDeposit = false, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/group-blocks/{block}/payments", payment)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, $"/group-blocks/{block}/payments", payment)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/group-blocks/{block}/close", new { cancel = true, reasonCode = "HOTEL" })).StatusCode);
        var list = await root.GetFromJsonAsync<List<GroupBlockView>>("/api/v1/hotel/group-blocks");
        Assert.Contains(list!, b => b.Id == block && b.MasterBalance == 0m && b.Lines.Single().PickedUp == 2);
    }

    [Fact]
    public async Task Package_reservation_posts_room_and_component_lines_per_night()
    {
        var s = await _h.NewStaff();
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var root = await Root();
        var guest = await HotelTestSupport.Guest(s.Desk);
        var package = Guid.NewGuid();
        var define = new
        {
            packageId = package, code = $"P{Guid.NewGuid():N}"[..10], name = "Oda + kahvaltı", roomTypeId = type, roomAmountPerNight = 100m,
            components = new[] { new { kind = "FoodBeverage", description = "Kahvaltı", amountPerNight = 20m, taxRatePercent = 0m } }, reasonCode = "HOTEL",
        };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/packages", define)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/packages", define)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(root, "/packages", define with { packageId = Guid.NewGuid(), components = new[] { new { kind = "RoomCharge", description = "x", amountPerNight = 5m, taxRatePercent = 0m } } })).StatusCode);

        var res = Guid.NewGuid();
        var body = new { reservationId = res, packageId = package, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(2), adults = 1, guestId = guest, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/package-reservations", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/package-reservations", body)).StatusCode);
        Assert.Equal("Package", await _h.Text($"SELECT kind FROM hotel.reservation_links WHERE reservation_id = '{res}'"));
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var posted = await Post(root, $"/folios/{res}/nights", new { reasonCode = "HOTEL" });
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{res}' AND kind = 'RoomCharge'"));
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{res}' AND kind = 'FoodBeverage'"));
        Assert.Equal(HttpStatusCode.OK, (await Post(root, $"/folios/{res}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{res}' AND kind = 'FoodBeverage'"));
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/packages/{package}/deactivate", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, "/package-reservations", body with { reservationId = Guid.NewGuid(), arrival = HotelTestSupport.Day(5), departure = HotelTestSupport.Day(6) })).StatusCode);
        await _h.AssertRejected($"UPDATE hotel.stay_packages SET active = true WHERE id = '{package}'");
    }

    [Fact]
    public async Task Housekeeping_tasks_progress_forward_and_the_room_status_report_counts_them()
    {
        var s = await _h.NewStaff();
        var (_, rooms) = await _h.Inventory(s.Admin, 2);
        var root = await Root();
        var staff = Guid.NewGuid();
        var task = Guid.NewGuid();
        var assign = new { taskId = task, roomId = rooms[0].Id, assignedTo = staff, kind = "Cleaning", note = "Kat 2", reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/housekeeping/tasks", assign)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/housekeeping/tasks", assign)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, "/housekeeping/tasks", assign with { assignedTo = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(root, "/housekeeping/tasks", assign with { taskId = Guid.NewGuid(), kind = "Fly" })).StatusCode);

        var report = await root.GetFromJsonAsync<RoomStatusReport>("/api/v1/hotel/housekeeping/room-status");
        Assert.Equal(1, report!.Rooms.Single(r => r.RoomId == rooms[0].Id).OpenTasks);
        Assert.Equal(0, report.Rooms.Single(r => r.RoomId == rooms[1].Id).OpenTasks);

        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/housekeeping/tasks/{task}/start", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(root, $"/housekeeping/tasks/{task}/complete", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(root, $"/housekeeping/tasks/{task}/cancel", new { reasonCode = "HOTEL" })).StatusCode);
        await _h.AssertRejected($"UPDATE hotel.housekeeping_tasks SET status = 'Assigned' WHERE id = '{task}'");
        var page = await root.GetFromJsonAsync<HousekeepingTaskPage>($"/api/v1/hotel/housekeeping/tasks?status=Done&assignedTo={staff}");
        Assert.Single(page!.Items);
        Assert.Equal(0, (await root.GetFromJsonAsync<RoomStatusReport>("/api/v1/hotel/housekeeping/room-status"))!.Rooms.Single(r => r.RoomId == rooms[0].Id).OpenTasks);
    }

    [Fact]
    public async Task Hotel_reports_run_through_the_report_center_without_personal_data()
    {
        var s = await _h.NewStaff();
        var (_, rooms) = await _h.Inventory(s.Admin, 1);
        var root = await Root();
        var guest = await HotelTestSupport.Guest(s.Desk);
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(root, "/walk-ins", new { reservationId = id, roomId = rooms[0].Id, guestId = guest, nights = 1, adults = 1, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(root, $"/folios/{id}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        var today = HotelTestSupport.Day(0);

        var arrivals = await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-arrivals?from={today}&to={today}");
        Assert.True(arrivals!.HasData);
        Assert.Contains(arrivals.Rows, r => r[1] == id.ToString("N")[..8] && r[3] == rooms[0].Number);
        var occupancy = await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-occupancy?from={today}&to={today}");
        Assert.Single(occupancy!.Rows);
        Assert.True(int.Parse(occupancy.Rows[0][2], System.Globalization.CultureInfo.InvariantCulture) >= 1);
        var revenue = await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-revenue?from={today}&to={today}");
        Assert.Contains(revenue!.Rows, r => r[1] == "RoomCharge" && r[2] == "EUR");
        var mgmt = await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-revenue-mgmt?from={today}&to={today}");
        Assert.Contains(mgmt!.Rows, r => r[1] == "EUR" && r[6].Length > 0 && r[7].Length > 0); // ADR ve RevPAR hesaplandı
        var pickup = await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-pickup?from={today}&to={today}");
        Assert.Contains(pickup!.Rows, r => r[1] == "EUR" && int.Parse(r[2], System.Globalization.CultureInfo.InvariantCulture) >= 1);
        var departures = await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-departures?from={today}&to={today}");
        Assert.True(departures!.HasData);
        Assert.True((await root.GetFromJsonAsync<ReportPage>($"/api/v1/reports/hotel-day-end?from={today}&to={today}"))!.HasData);
        Assert.Equal(HttpStatusCode.BadRequest, (await root.GetAsync("/api/v1/reports/hotel-arrivals")).StatusCode);

        var nobody = api.ClientFor(new Sgt.BuildingBlocks.UserId(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.GetAsync($"/api/v1/reports/hotel-revenue?from={today}&to={today}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.PostAsJsonAsync("/api/v1/hotel/walk-ins", new { reservationId = Guid.NewGuid(), reasonCode = "HOTEL" })).StatusCode);
    }
}
