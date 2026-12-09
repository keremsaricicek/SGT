using System.Net;
using System.Net.Http.Json;
using Sgt.Modules.Hotel.Application.Guests;

namespace Sgt.Api.Tests;

/// <summary>Misafir profili (VIP, tercih, not): izinler, doğrulama, şifreli depolama, denetim özeti serbest metin içermez, anonimleştirme temizler, tenant kapsamı; gerçek PostgreSQL.</summary>
[Collection("Hotel")]
public sealed class GuestProfileApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly HotelTestSupport _h = new(api);

    [Fact]
    public async Task Profile_is_permissioned_validated_encrypted_audited_without_free_text_and_cleared_on_anonymization()
    {
        var s = await _h.NewStaff(["hotel.guests:update_profile", "hotel.guests:view_profile", "hotel.guests:view", "hotel.guests:anonymize_request"], ["hotel.guests:anonymize_approve"]);
        var guest = await HotelTestSupport.Guest(s.Desk);
        const string Secret = "Sessiz-oda-gizli-tercih-XYZ";
        const string Note = "Resepsiyon-notu-gizli-ABC";
        string Url(Guid id) => $"/api/v1/hotel/guests/{id}/profile";

        // İzin: ayrı kod; izinsiz kullanıcı 403.
        var nobody = await _h.NewStaff();
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.Desk.GetAsync(Url(guest))).StatusCode);

        // Doğrulama: seviye, uzunluk, denetim karakteri, neden kodu, bilinmeyen misafir.
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Platin", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", preferences = new string('a', 501), reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", notes = new string('a', 1001), reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", notes = "x\u0000y", reasonCode = "HOTEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", reasonCode = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Desk.PutAsJsonAsync(Url(Guid.NewGuid()), new { vipLevel = "Vip", reasonCode = "HOTEL" })).StatusCode);

        // Tenant kapsamı: başka tenant'ın kullanıcısı bu misafiri göremez/güncelleyemez.
        var foreign = api.ClientFor(s.DeskUser, new Sgt.BuildingBlocks.TenantId(Guid.NewGuid()));
        Assert.True((await foreign.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", reasonCode = "HOTEL" })).StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized);

        // Güncelleme + idempotent tekrar + okuma.
        var body = new { vipLevel = "Vvip", preferences = Secret, notes = Note, reasonCode = "HOTEL" };
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PutAsJsonAsync(Url(guest), body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PutAsJsonAsync(Url(guest), body)).StatusCode);
        var profile = (await s.Desk.GetFromJsonAsync<GuestProfileView>(Url(guest)))!;
        Assert.Equal(("Vvip", Secret, Note), (profile.VipLevel, profile.Preferences, profile.Notes));
        Assert.Equal("Vvip", (await s.Desk.GetFromJsonAsync<GuestView>($"/api/v1/hotel/guests/{guest}"))!.VipLevel);

        // Depoda şifreli (düz metin yok); denetim olayı bir kez, serbest metin içermez.
        Assert.Equal(0L, await _h.Count($"SELECT count(*) FROM hotel.guests WHERE id = '{guest}' AND (preferences_cipher LIKE '%{Secret}%' OR notes_cipher LIKE '%{Note}%')"));
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.guests WHERE id = '{guest}' AND preferences_cipher IS NOT NULL AND notes_cipher IS NOT NULL AND vip_level = 'Vvip'"));
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE payload::text LIKE '%GuestProfileUpdated%' AND payload::text LIKE '%{guest}%'"));
        Assert.Equal(0L, await _h.Count($"SELECT count(*) FROM hotel.outbox_messages WHERE payload::text LIKE '%{Secret}%' OR payload::text LIKE '%{Note}%'"));

        // Boş metin temizler.
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PutAsJsonAsync(Url(guest), new { vipLevel = "Vip", preferences = " ", notes = (string?)null, reasonCode = "HOTEL" })).StatusCode);
        var cleared = (await s.Desk.GetFromJsonAsync<GuestProfileView>(Url(guest)))!;
        Assert.Equal(("Vip", null, null), (cleared.VipLevel, cleared.Preferences, cleared.Notes));

        // Anonimleştirme profili temizler; sonra güncellenemez; tetikleyici anonim kayda tercih yazdırmaz.
        Assert.Equal(HttpStatusCode.NoContent, (await s.Desk.PutAsJsonAsync(Url(guest), body)).StatusCode);
        var request = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await s.Desk.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations", new { requestId = request, reasonCode = "KVKK" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Manager.PostAsJsonAsync($"/api/v1/hotel/guests/{guest}/anonymizations/{request}/decision", new { approve = true, reasonCode = "KVKK" })).StatusCode);
        Assert.Equal(1L, await _h.Count($"SELECT count(*) FROM hotel.guests WHERE id = '{guest}' AND anonymized_at IS NOT NULL AND preferences_cipher IS NULL AND notes_cipher IS NULL AND vip_level = 'None'"));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Desk.PutAsJsonAsync(Url(guest), body)).StatusCode);
    }
}
