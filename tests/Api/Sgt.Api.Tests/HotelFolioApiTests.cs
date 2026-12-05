using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Settings;

namespace Sgt.Api.Tests;

/// <summary>Otel folio, ödeme, ters kayıt, çıkış, vergi önerisi (Spec 042): gerçek host + PostgreSQL.</summary>
[Collection("Hotel")]
public sealed class HotelFolioApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    [Fact]
    public async Task Stay_folio_nights_charges_payments_reversal_checkout_and_db_guards()
    {
        var s = await _h.NewStaff(
            ["hotel.folios:post", "hotel.folios:post_nights", "hotel.folios:reverse_request", "hotel.payments:take", "hotel.settings:propose"],
            ["hotel.folios:reverse_approve", "hotel.settings:approve"]);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var guest = await HotelTestSupport.Guest(s.Desk);
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 2, guest)).StatusCode);

        // girişten önce folio işlemi yok
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);

        // gece ücreti: idempotent
        var nights = await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/nights", new { reasonCode = "HOTEL" });
        Assert.Equal(HttpStatusCode.OK, nights.StatusCode);
        Assert.Equal(1, (await nights.Content.ReadFromJsonAsync<PostNightsResultDto>())!.Posted);
        Assert.Equal(0, (await (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/nights", new { reasonCode = "HOTEL" })).Content.ReadFromJsonAsync<PostNightsResultDto>())!.Posted);

        // harcama: idempotent, farklı içerikle aynı anahtar çakışır
        var charge = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Charge(s.Desk, res, charge, "FoodBeverage", 40m)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Charge(s.Desk, res, charge, "FoodBeverage", 40m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Charge(s.Desk, res, charge, "FoodBeverage", 41m)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Charge(s.Desk, res, Guid.NewGuid(), "Cash", 5m)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Charge(s.Desk, res, Guid.NewGuid(), "Spa", 0m)).StatusCode);
        var folio = await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}");
        Assert.Equal(140m, folio!.Balance);
        Assert.Equal("Open", folio.Status);
        Assert.Equal(2, folio.Entries.Count);

        // vergi önerisi: dört göz; onaylanan oran sonraki harcamaya uygulanır
        var proposal = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/settings/tax/proposals", new { proposalId = proposal, ratePercent = 15m, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/settings/tax/proposals/{proposal}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Manager.PostAsJsonAsync($"/api/v1/hotel/settings/tax/proposals/{proposal}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        var settings = await s.Manager.GetFromJsonAsync<TaxSettingsView>("/api/v1/hotel/settings/tax");
        Assert.Contains(settings!.Proposals, p => p.Id == proposal && p.Status == "Approved");
        var spa = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Charge(s.Desk, res, spa, "Spa", 115m)).StatusCode);
        var withSpa = await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}");
        Assert.Equal(15m, withSpa!.Entries.Single(e => e.Id == spa).Tax);
        var reset = Guid.NewGuid();
        await s.Desk.PostAsJsonAsync("/api/v1/hotel/settings/tax/proposals", new { proposalId = reset, ratePercent = 0m, reasonCode = "HOTEL" });
        await s.Manager.PostAsJsonAsync($"/api/v1/hotel/settings/tax/proposals/{reset}/decision", new { approve = true, reasonCode = "HOTEL" });

        // ters kayıt: istek + farklı kişi onayı
        var request = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/reversals", new { requestId = request, entryId = spa, note = "Yanlış kalem", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/reversals/{request}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Manager.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/reversals/{request}/decision", new { approve = true, reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(140m, (await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}"))!.Balance);

        // ödeme: aşırı ödeme ve Comp hakkı yok reddedilir; çıkış bakiye sıfır olmadan reddedilir
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(s.Desk, res, Guid.NewGuid(), "Cash", 500m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Pay(s.Desk, res, Guid.NewGuid(), "Comp", 10m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-out", new { reasonCode = "HOTEL" })).StatusCode);
        var pay = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Pay(s.Desk, res, pay, "Cash", 140m)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Pay(s.Desk, res, pay, "Cash", 140m)).StatusCode);
        Assert.Equal(0m, (await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}"))!.Balance);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE type LIKE '%HotelPaymentReceivedV1%' AND payload::text LIKE '%{pay}%'"));

        // çıkış: folio kapanır, oda kirli olur, tekrar istek etkisiz
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-out", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-out", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal("Closed", (await s.Desk.GetFromJsonAsync<FolioView>($"/api/v1/hotel/folios/{res}"))!.Status);
        Assert.Equal("Dirty", await _h.Text($"SELECT status FROM hotel.rooms WHERE id = '{rooms[0].Id}'"));
        Assert.Equal(HttpStatusCode.Conflict, (await Charge(s.Desk, res, Guid.NewGuid(), "Spa", 10m)).StatusCode);

        // yetki
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Manager.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/payments", new { paymentId = Guid.NewGuid(), method = "Cash", amount = 1m, isDeposit = false, reasonCode = "HOTEL" })).StatusCode);

        // DB korumaları
        await _h.AssertRejected($"UPDATE hotel.folio_entries SET amount = 1 WHERE id = '{charge}'");
        await _h.AssertRejected($"DELETE FROM hotel.folio_entries WHERE id = '{charge}'");
        await _h.AssertRejected($"DELETE FROM hotel.folios WHERE id = '{res}'");
        await _h.AssertRejected($"UPDATE hotel.folios SET status = 'Open', closed_at = NULL WHERE id = '{res}'");
        await _h.AssertRejected($"INSERT INTO hotel.folio_entries (tenant_id, id, folio_id, kind, direction, amount, tax_rate_percent, description, actor_id, terminal, reason_code, correlation_id, at, is_deposit) SELECT tenant_id, gen_random_uuid(), id, 'Other', 'Debit', 5, 0, 'x', gen_random_uuid(), 't', 'X', gen_random_uuid(), now(), false FROM hotel.folios WHERE id = '{res}'");
        await _h.AssertRejected($"UPDATE hotel.tax_rate_proposals SET rate_percent = 99 WHERE id = '{proposal}'");
        await _h.AssertRejected($"UPDATE hotel.folio_reversals SET status = 'Rejected' WHERE id = '{request}'");
    }

    [Fact]
    public async Task Folio_totals_must_match_entries_at_commit()
    {
        var s = await _h.NewStaff(["hotel.folios:post_nights"]);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 1, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        var ci = await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" });
        Assert.True(ci.StatusCode == HttpStatusCode.NoContent, await ci.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/nights", new { reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folios WHERE id = '{res}'"));
        await _h.AssertRejected($"UPDATE hotel.folios SET debit_total = debit_total + 1 WHERE id = '{res}'");
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{res}'"));
    }

    private static Task<HttpResponseMessage> Charge(HttpClient c, Guid res, Guid id, string kind, decimal amount) =>
        c.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = id, kind, amount, description = "Test", reasonCode = "HOTEL" });

    private static Task<HttpResponseMessage> Pay(HttpClient c, Guid res, Guid id, string method, decimal amount) =>
        c.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/payments", new { paymentId = id, method, amount, isDeposit = false, reasonCode = "HOTEL" });

    private sealed record PostNightsResultDto(int Posted);
}
