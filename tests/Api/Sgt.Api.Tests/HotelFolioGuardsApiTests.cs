using System.Net;
using System.Net.Http.Json;

namespace Sgt.Api.Tests;

/// <summary>Finans denetçisi düzeltmeleri: tutar üst sınırı (400), paralel ödeme, bekleyen karar alanlarının DB'de kilitlenmesi, dört göz CHECK.</summary>
[Collection("Hotel")]
public sealed class HotelFolioGuardsApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    private async Task<(HotelTestSupport.Staff Staff, Guid Res)> InHouse()
    {
        var s = await _h.NewStaff(
            ["hotel.folios:post", "hotel.folios:post_nights", "hotel.folios:reverse_request", "hotel.payments:take", "hotel.settings:propose"], ["hotel.folios:reverse_approve", "hotel.settings:approve"]);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 2, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        return (s, res);
    }

    [Fact]
    public async Task Amount_above_ceiling_is_400_for_charge_and_payment_not_500()
    {
        var (s, res) = await InHouse();
        foreach (var amount in new[] { 100_000_000.01m, 1_000_000_000_000_000m, 99_999_999_999_999_999m })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = Guid.NewGuid(), kind = "Spa", amount, description = "x", reasonCode = "HOTEL" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/payments", new { paymentId = Guid.NewGuid(), method = "Cash", amount, isDeposit = true, reasonCode = "HOTEL" })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = Guid.NewGuid(), kind = "Spa", amount = 100_000_000m, description = "x", reasonCode = "HOTEL" })).StatusCode);
    }

    [Fact]
    public async Task Parallel_payments_never_overpay_the_folio()
    {
        var (s, res) = await InHouse();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = Guid.NewGuid(), kind = "Spa", amount = 100m, description = "x", reasonCode = "HOTEL" })).StatusCode);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/payments", new { paymentId = Guid.NewGuid(), method = "Cash", amount = 100m, isDeposit = false, reasonCode = "HOTEL" })));

        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE folio_id = '{res}' AND kind = 'Cash'"));

        // aynı ödeme kimliğiyle paralel istek: tek kayıt
        var same = Guid.NewGuid();
        var (s2, res2) = await InHouse();
        await s2.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res2}/charges", new { entryId = Guid.NewGuid(), kind = "Spa", amount = 50m, description = "x", reasonCode = "HOTEL" });
        var dup = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            s2.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res2}/payments", new { paymentId = same, method = "Cash", amount = 50m, isDeposit = false, reasonCode = "HOTEL" })));
        Assert.All(dup, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        Assert.Contains(dup, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_entries WHERE id = '{same}'"));
    }

    [Fact]
    public async Task Pending_decision_request_fields_are_locked_and_decider_must_differ_in_the_database()
    {
        var (s, res) = await InHouse();
        var charge = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = charge, kind = "Spa", amount = 20m, description = "x", reasonCode = "HOTEL" })).StatusCode);
        var request = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/reversals", new { requestId = request, entryId = charge, note = "Yanlış", reasonCode = "HOTEL" })).StatusCode);
        var proposal = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/settings/tax/proposals", new { proposalId = proposal, ratePercent = 7m, reasonCode = "HOTEL" })).StatusCode);

        // Pending iken talep alanları değişmez
        await _h.AssertRejected($"UPDATE hotel.folio_reversals SET requested_by = gen_random_uuid() WHERE id = '{request}'");
        await _h.AssertRejected($"UPDATE hotel.folio_reversals SET entry_id = gen_random_uuid() WHERE id = '{request}'");
        await _h.AssertRejected($"UPDATE hotel.folio_reversals SET note = 'başka' WHERE id = '{request}'");
        await _h.AssertRejected($"UPDATE hotel.tax_rate_proposals SET rate_percent = 99 WHERE id = '{proposal}'");
        await _h.AssertRejected($"UPDATE hotel.tax_rate_proposals SET proposed_by = gen_random_uuid() WHERE id = '{proposal}'");
        // dört göz CHECK: karar veren talep edenle aynı olamaz (tetikleyiciden önce/sonra fark etmez)
        await _h.AssertRejected($"UPDATE hotel.folio_reversals SET status = 'Approved', decided_by = requested_by, decided_at = now() WHERE id = '{request}'");
        await _h.AssertRejected($"UPDATE hotel.tax_rate_proposals SET status = 'Approved', decided_by = proposed_by, decided_at = now() WHERE id = '{proposal}'");
        // meşru karar yine geçer
        await _h.Execute($"UPDATE hotel.folio_reversals SET status = 'Rejected', decided_by = gen_random_uuid(), decided_at = now() WHERE id = '{request}'");
    }
}
