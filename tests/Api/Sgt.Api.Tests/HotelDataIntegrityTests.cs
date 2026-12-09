using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Hotel.Application.Guests;
using Sgt.Modules.Hotel.Application.Settings;

namespace Sgt.Api.Tests;

/// <summary>Veri sağlığı denetimi (05.12.2026): misafir belge tekilliği, bekleyen düzeltme tekilliği + FK, ad/belge araması indeksi ve sayfalama, öneri sayfalama.</summary>
[Collection("Hotel")]
public sealed class HotelDataIntegrityTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    private static object GuestBody(Guid id, string document, string last = "Konuk", string first = "Test") =>
        new { guestId = id, firstName = first, lastName = last, nationality = "TR", birthDate = "1985-05-05", documentType = "Passport", documentNumber = document, phone = (string?)null, reasonCode = "HOTEL" };

    [Fact]
    public async Task Same_document_cannot_create_a_second_guest_even_in_parallel_and_the_answer_is_409()
    {
        var s = await _h.NewStaff();
        var document = $"D{Guid.NewGuid():N}"[..12];
        Assert.Equal(1L, await _h.Count("SELECT count(*) FROM pg_indexes WHERE schemaname = 'hotel' AND indexname = 'ix_guests_tenant_id_document_index' AND indexdef LIKE 'CREATE UNIQUE INDEX%'"));

        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/guests", GuestBody(Guid.NewGuid(), document))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/guests", GuestBody(Guid.NewGuid(), document))).StatusCode);

        var race = $"R{Guid.NewGuid():N}"[..12];
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => s.Desk.PostAsJsonAsync("/api/v1/hotel/guests", GuestBody(Guid.NewGuid(), race))));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Only_one_pending_reversal_per_entry_and_the_entry_must_exist()
    {
        var s = await _h.NewStaff(
            ["hotel.folios:post", "hotel.folios:post_nights", "hotel.folios:reverse_request", "hotel.payments:take"], ["hotel.folios:reverse_approve"]);
        var (type, rooms) = await _h.Inventory(s.Admin, 1);
        var res = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await HotelTestSupport.Reserve(s.Desk, type, res, 0, 2, await HotelTestSupport.Guest(s.Desk))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/reservations/{res}/check-in", new { roomId = rooms[0].Id, reasonCode = "HOTEL" })).StatusCode);
        var entry = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/charges", new { entryId = entry, kind = "Spa", amount = 50m, description = "x", reasonCode = "HOTEL" })).StatusCode);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            s.Desk.PostAsJsonAsync($"/api/v1/hotel/folios/{res}/reversals", new { requestId = Guid.NewGuid(), entryId = entry, note = "Yanlış", reasonCode = "HOTEL" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await _h.Count($"SELECT count(*) FROM hotel.folio_reversals WHERE entry_id = '{entry}'"));

        const string copy = "INSERT INTO hotel.folio_reversals (tenant_id, id, folio_id, entry_id, note, status, requested_by, requested_at, request_terminal, request_reason_code, request_correlation_id) " +
            "SELECT tenant_id, gen_random_uuid(), folio_id, {0}, note, 'Pending', requested_by, requested_at, request_terminal, request_reason_code, request_correlation_id FROM hotel.folio_reversals WHERE entry_id = '{1}'";
        await _h.AssertRejected(string.Format(System.Globalization.CultureInfo.InvariantCulture, copy, $"'{entry}'", entry)); // ikinci Pending: kısmi UNIQUE
        await _h.AssertRejected(string.Format(System.Globalization.CultureInfo.InvariantCulture, copy, $"'{Guid.NewGuid()}'", entry)); // olmayan kalem: FK
    }

    [Fact]
    public async Task Guest_search_uses_prefix_indexes_pages_with_a_cursor_and_never_truncates_silently()
    {
        var s = await _h.NewStaff();
        var last = $"Zz{Guid.NewGuid():N}"[..10];
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/guests", GuestBody(Guid.NewGuid(), $"S{Guid.NewGuid():N}"[..12], last, $"Ad{i}"))).StatusCode);
        }

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = $"/api/v1/hotel/guests?term={last[..8].ToUpperInvariant()}&limit=2" + (cursor is null ? string.Empty : $"&cursor={Uri.EscapeDataString(cursor)}");
            var page = (await s.Desk.GetFromJsonAsync<GuestPage>(url))!;
            Assert.Equal(page.NextCursor is not null, page.HasMore);
            seen.AddRange(page.Items.Select(g => g.Id));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        Assert.Equal(3, pages);
        Assert.Equal(5, seen.Distinct().Count());
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.GetAsync("/api/v1/hotel/guests?term=abc&cursor=bozuk!")).StatusCode);


        // önek indeksi gerçekten kullanılır (küçük tabloda planlayıcıyı seq scan'den vazgeçirerek)
        await using var connection = new Npgsql.NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await new Npgsql.NpgsqlCommand("SET LOCAL enable_seqscan = off; DROP INDEX hotel.ix_guests_tenant_id_last_name;", connection, tx).ExecuteNonQueryAsync(); // işlem geri alınır; düz btree yokken önek indeksi seçilmeli
        var plan = new System.Text.StringBuilder();
        await using (var explain = new Npgsql.NpgsqlCommand("EXPLAIN SELECT id FROM hotel.guests WHERE tenant_id = '00000000-0000-0000-0000-000000000001' AND lower(last_name) LIKE 'zz%' ESCAPE '\\'", connection, tx))
        await using (var reader = await explain.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                plan.AppendLine(reader.GetString(0));
            }
        }

        Assert.Contains("_name_prefix", plan.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tax_proposals_are_paged_and_report_has_more()
    {
        var s = await _h.NewStaff(["hotel.settings:propose"], ["hotel.settings:view"]);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync("/api/v1/hotel/settings/tax/proposals", new { proposalId = Guid.NewGuid(), ratePercent = 5m + i, reasonCode = "HOTEL" })).StatusCode);
        }

        var first = (await s.Manager.GetFromJsonAsync<TaxSettingsView>("/api/v1/hotel/settings/tax?limit=1"))!;
        Assert.Single(first.Proposals);
        Assert.True(first.HasMoreProposals);
        var next = (await s.Manager.GetFromJsonAsync<TaxSettingsView>($"/api/v1/hotel/settings/tax?limit=1&cursor={Uri.EscapeDataString(first.NextProposalCursor!)}"))!;
        Assert.NotEqual(first.Proposals[0].Id, next.Proposals[0].Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Manager.GetAsync("/api/v1/hotel/settings/tax?cursor=bozuk")).StatusCode);
    }
}
