using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Sgt.Modules.Hotel.Application.Guests;

namespace Sgt.Api.Tests;

/// <summary>Spec 054 KK1 + KK4: misafir anonimleştirme (dört göz) ve tablo UPDATE korumasının kapsamı; gerçek PostgreSQL.</summary>
[Collection("Hotel")]
public sealed class GuestAnonymizationApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    [Fact]
    public async Task Anonymization_needs_a_second_user_masks_personal_fields_and_the_table_guard_is_scoped()
    {
        var s = await _h.NewStaff(["hotel.guests:anonymize_request", "hotel.guests:view"], ["hotel.guests:anonymize_approve", "hotel.guests:view"]);
        var guest = await HotelTestSupport.Guest(s.Desk, "ANONTEST" + Guid.NewGuid().ToString("N")[..6]);
        var request = Guid.NewGuid();

        var open = await s.Desk.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations", new { requestId = request, reasonCode = "KVKK" });
        var again = await s.Desk.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" });
        var noPermission = await s.Desk.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" });
        var before = await s.Desk.GetFromJsonAsync<GuestView>($"/api/v1/hotel/guests/{guest}");
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();

        // Onaydan önce: kişisel alanlar komut dışında değiştirilemez; kimlik/oyuncu alanı serbest kalır.
        await AssertRejected(connection, $"UPDATE hotel.guests SET first_name = 'Gizli' WHERE id = '{guest}'");
        await AssertRejected(connection, $"UPDATE hotel.guests SET anonymized_at = now() WHERE id = '{guest}'");

        var approved = await s.Manager.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" });
        var after = await s.Desk.GetFromJsonAsync<GuestView>($"/api/v1/hotel/guests/{guest}");

        Assert.Equal(HttpStatusCode.Created, open.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, noPermission.StatusCode);
        Assert.Equal("Test", before!.FirstName);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Equal("ANON", after!.FirstName);
        Assert.StartsWith("ANON-", after.LastName, StringComparison.Ordinal);
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.guests WHERE id = '{guest}' AND anonymized_at IS NOT NULL AND birth_date IS NULL AND phone_cipher IS NULL"));
        Assert.True(await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE payload::text LIKE '%GuestAnonymized%' AND payload::text LIKE '%{guest}%'") >= 1);

        // Anonimleştirme geri alınamaz ve silinemez; başka alanlar değiştirilemez.
        await AssertRejected(connection, $"UPDATE hotel.guests SET first_name = 'Geri' WHERE id = '{guest}'");
        await AssertRejected(connection, $"UPDATE hotel.guests SET anonymized_at = NULL WHERE id = '{guest}'");
        await AssertRejected(connection, $"DELETE FROM hotel.guests WHERE id = '{guest}'");
        await AssertRejected(connection, $"UPDATE hotel.guest_anonymizations SET status = 'Pending' WHERE id = '{request}'");
        await AssertRejected(connection, $"DELETE FROM hotel.guest_anonymizations WHERE id = '{request}'");
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations", new { requestId = Guid.NewGuid(), reasonCode = "KVKK" })).StatusCode);
    }

    private static async Task AssertRejected(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
