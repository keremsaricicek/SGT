using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Hotel.Application.Billing;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Operations;

namespace Sgt.Api.Tests;

/// <summary>Otel fiyat planı, gece denetimi, fatura, folio bölme, cari hesap, tanım düzenleme (Spec 059-063): gerçek host + PostgreSQL.</summary>
[Collection("Hotel")]
public sealed class HotelBillingApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] Perms =
    [
        "hotel.rate_plans:define", "hotel.rate_plans:season", "hotel.rate_plans:deactivate", "hotel.rate_plans:view", "hotel.reservations:view",
        "hotel.night_audit:run", "hotel.night_audit:view", "hotel.invoices:issue", "hotel.invoices:view", "hotel.folios:view", "hotel.folios:split", "hotel.folios:transfer",
        "hotel.folios:post", "hotel.folios:post_nights", "hotel.payments:take", "hotel.city_ledger:define", "hotel.city_ledger:view", "hotel.city_ledger:transfer", "hotel.city_ledger:settle",
        "hotel.room_types:edit", "hotel.room_types:deactivate", "hotel.rooms:edit", "hotel.rooms:deactivate",
    ];

    private readonly HotelTestSupport _h = new(api);

    private static string Url(string path) => $"/api/v1/hotel/{path}";

    private static Task<HttpResponseMessage> Post(HttpClient c, string path, object body) => c.PostAsJsonAsync(Url(path), body);

    private static async Task<Guid> ClosedStay(HttpClient desk, Guid type, Guid room, Guid? plan = null)
    {
        var res = Guid.NewGuid();
        var made = await desk.PostAsJsonAsync(Url("reservations"), new
        {
            reservationId = res, roomTypeId = type, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(1), adults = 1, guestId = await HotelTestSupport.Guest(desk), ratePlanId = plan, reasonCode = "HOTEL",
        });
        Assert.True(made.StatusCode == HttpStatusCode.Created, await made.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await Post(desk, $"reservations/{res}/check-in", new { roomId = room, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(desk, $"folios/{res}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        var folio = (await desk.GetFromJsonAsync<FolioView>(Url($"folios/{res}")))!;
        Assert.Equal(HttpStatusCode.OK, (await Post(desk, $"folios/{res}/payments", new { paymentId = Guid.NewGuid(), method = "Cash", amount = folio.Balance, isDeposit = false, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(desk, $"reservations/{res}/check-out", new { reasonCode = "HOTEL" })).StatusCode);
        return res;
    }

    [Fact]
    public async Task Rate_plan_prices_reservation_and_night_audit_is_idempotent()
    {
        var s = await _h.NewStaff(Perms);
        var (type, rooms) = await _h.Inventory(s.Admin, 3);
        var plan = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(s.Desk, "rate-plans", new { ratePlanId = plan, roomTypeId = type, code = $"P{plan:N}"[..10], name = "Sezon", baseRate = 100m, minNights = 1, reasonCode = "HOTEL" })).StatusCode);
        var season = new { seasonId = Guid.NewGuid(), from = HotelTestSupport.Day(1), to = HotelTestSupport.Day(3), rate = 150m, minNights = 1, closedToArrival = false, closedToDeparture = false, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.Created, (await Post(s.Desk, $"rate-plans/{plan}/seasons", season)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(s.Desk, $"rate-plans/{plan}/seasons", season)).StatusCode); // aynı anahtar
        Assert.Equal(HttpStatusCode.Conflict, (await Post(s.Desk, $"rate-plans/{plan}/seasons", season with { seasonId = Guid.NewGuid() })).StatusCode); // çakışma

        var res = Guid.NewGuid();
        var made = await s.Desk.PostAsJsonAsync(Url("reservations"), new { reservationId = res, roomTypeId = type, arrival = HotelTestSupport.Day(0), departure = HotelTestSupport.Day(2), adults = 1, guestId = await HotelTestSupport.Guest(s.Desk), ratePlanId = plan, reasonCode = "HOTEL" });
        Assert.True(made.StatusCode == HttpStatusCode.Created, await made.Content.ReadAsStringAsync());
        Assert.Equal(250m, await TotalOf(res));
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);

        var audit = await Post(s.Desk, "night-audits", new { businessDate = HotelTestSupport.Day(0), reasonCode = "HOTEL" });
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var first = (await audit.Content.ReadFromJsonAsync<NightAuditView>())!;
        Assert.Equal(1, first.NightsPosted);
        Assert.False(first.AlreadyClosed);
        var again = (await (await Post(s.Desk, "night-audits", new { businessDate = HotelTestSupport.Day(0), reasonCode = "HOTEL" })).Content.ReadFromJsonAsync<NightAuditView>())!;
        Assert.True(again.AlreadyClosed);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{res}' AND kind = 'RoomCharge'"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(s.Desk, "night-audits", new { businessDate = HotelTestSupport.Day(5), reasonCode = "HOTEL" })).StatusCode);

        // DB koruması: aynı plan içinde sezon aralığı çakışması reddedilir
        await _h.AssertRejected($"INSERT INTO hotel.rate_seasons (id, tenant_id, rate_plan_id, date_from, date_to, rate, min_nights, closed_to_arrival, closed_to_departure) SELECT gen_random_uuid(), tenant_id, rate_plan_id, date_from, date_to, rate, min_nights, false, false FROM hotel.rate_seasons WHERE rate_plan_id = '{plan}'");
    }

    private async Task<decimal> TotalOf(Guid res)
    {
        var text = await _h.Text($"SELECT total_amount FROM hotel.reservations WHERE id = '{res}'");
        return decimal.Parse(text!, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Invoice_numbers_stay_gapless_under_parallel_issue_and_split_city_ledger_flow_works()
    {
        var s = await _h.NewStaff(Perms);
        var (type, rooms) = await _h.Inventory(s.Admin, 6);
        var stays = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            stays.Add(await ClosedStay(s.Desk, type, rooms[i].Id));
        }

        var results = await Task.WhenAll(stays.Select(f => Post(s.Desk, $"folios/{f}/invoice", new { invoiceId = Guid.NewGuid(), billToName = "Acme Ltd", billToTaxNo = "123", reasonCode = "HOTEL" })));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var numbers = (await Task.WhenAll(results.Select(r => r.Content.ReadFromJsonAsync<IssuedInvoice>()))).Select(i => i!.Number).Order().ToList();
        Assert.Equal(Enumerable.Range(1, 4).Select(n => $"FAT-{HotelTestSupport.Day(0)[..4]}-{n:000000}"), numbers);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(s.Desk, $"folios/{stays[0]}/invoice", new { invoiceId = Guid.NewGuid(), billToName = "Acme Ltd", billToTaxNo = "123", reasonCode = "HOTEL" })).StatusCode);
        await _h.AssertRejected("UPDATE hotel.invoice_counters SET last_number = last_number + 5");
        await _h.AssertRejected("DELETE FROM hotel.invoices");

        // makbuz: nakit ödemeden, ayrı seri
        var cash = (await s.Desk.GetFromJsonAsync<FolioView>(Url($"folios/{stays[0]}")))!.Entries.Single(e => e.Kind == "Cash");
        var receipt = await Post(s.Desk, $"folios/{stays[0]}/payments/{cash.Id}/receipt", new { invoiceId = Guid.NewGuid(), reasonCode = "HOTEL" });
        Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
        Assert.StartsWith("MAK-", (await receipt.Content.ReadFromJsonAsync<IssuedInvoice>())!.Number, StringComparison.Ordinal);
        Assert.Equal(5, (await s.Desk.GetFromJsonAsync<InvoicePage>(Url("invoices")))!.Items.Count);

        // folio bölme + aktarım + cari hesap
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 2, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"reservations/{res}/check-in", new { roomId = rooms[4].Id, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(s.Desk, $"folios/{res}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        var split = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(s.Desk, $"reservations/{res}/folios", new { folioId = split, label = "Şirket", reasonCode = "HOTEL" })).StatusCode);
        var night = (await s.Desk.GetFromJsonAsync<FolioView>(Url($"folios/{res}")))!.Entries.First(e => e.Kind == "RoomCharge");
        var transfer = new { transferId = Guid.NewGuid(), entryId = night.Id, toFolioId = split, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"folios/{res}/transfers", transfer)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"folios/{res}/transfers", transfer)).StatusCode);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{split}'"));

        var account = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Post(s.Desk, "city-ledger/accounts", new { accountId = account, code = $"C{account:N}"[..10], name = "Acme Ltd", currency = "EUR", reasonCode = "HOTEL" })).StatusCode);
        var toLedger = new { accountId = account, entryId = Guid.NewGuid(), reasonCode = "HOTEL" };
        var lg = await Post(s.Desk, $"folios/{split}/city-ledger", toLedger); Assert.True(lg.StatusCode == HttpStatusCode.OK, await lg.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await Post(s.Desk, $"folios/{split}/city-ledger", toLedger)).StatusCode);
        var detail = (await s.Desk.GetFromJsonAsync<CityLedgerDto>(Url($"city-ledger/accounts/{account}")))!;
        Assert.Equal(100m, detail.Balance);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(s.Desk, $"city-ledger/accounts/{account}/settlements", new { entryId = Guid.NewGuid(), method = "BankTransfer", amount = 100.01m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(s.Desk, $"city-ledger/accounts/{account}/settlements", new { entryId = Guid.NewGuid(), method = "BankTransfer", amount = 100m, reasonCode = "HOTEL" })).StatusCode);
        await _h.AssertRejected($"UPDATE hotel.city_ledger_accounts SET balance = 0 WHERE id = '{account}'");
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Manager.PostAsJsonAsync(Url($"city-ledger/accounts/{account}/settlements"), new { entryId = Guid.NewGuid(), method = "Card", amount = 1m, reasonCode = "HOTEL" })).StatusCode);
    }

    [Fact]
    public async Task Room_type_and_room_edit_and_deactivate_rules()
    {
        var s = await _h.NewStaff(Perms);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"room-types/{type}/update", new { name = "Deluxe", maxOccupancy = 3, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal("Deluxe", await _h.Text($"SELECT name FROM hotel.room_types WHERE id = '{type}'"));
        await _h.AssertRejected($"UPDATE hotel.room_types SET nightly_rate = 1 WHERE id = '{type}'");
        Assert.Equal(HttpStatusCode.Conflict, (await Post(s.Desk, $"room-types/{type}/active", new { active = false, reasonCode = "HOTEL" })).StatusCode); // aktif oda var
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"rooms/{rooms[0].Id}/update", new { number = rooms[0].Number, floor = 4, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"rooms/{rooms[0].Id}/active", new { active = false, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(s.Desk, $"room-types/{type}/active", new { active = false, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await HotelTestSupport.Reserve(s.Desk, type, Guid.NewGuid(), 3, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Manager.PostAsJsonAsync(Url($"rooms/{rooms[0].Id}/active"), new { active = true, reasonCode = "HOTEL" })).StatusCode);
    }

    private sealed record CityLedgerDto(Guid Id, string Code, string Name, string Currency, decimal Balance);
}
