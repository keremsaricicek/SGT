using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Misafir profili: seviye/uzunluk doğrulaması, idempotent tekrar, denetim özeti serbest metin içermez, anonim misafir güncellenmez.</summary>
public sealed class GuestProfileTests
{
    private static Guest NewGuest() =>
        Guest.Register(Guid.NewGuid(), T.Tenant, "Ayşe", "Yılmaz", "TR", null, "Passport", "P1234567", null, T.Today, T.Audit(), T.Now).Value;

    [Fact]
    public void Update_sets_fields_once_and_audit_has_no_free_text()
    {
        var guest = NewGuest();
        guest.ClearPendingChanges();

        Assert.True(guest.UpdateProfile("vip", " Sessiz oda ", "Gizli not", T.Audit(), T.Now).IsSuccess);
        Assert.True(guest.UpdateProfile("Vip", "Sessiz oda", "Gizli not", T.Audit(), T.Now).IsSuccess); // aynı değerler: etkisiz

        var change = Assert.Single(guest.PendingChanges);
        Assert.Equal((GuestVipLevel.Vip, "Sessiz oda", "Gizli not"), (guest.VipLevel, guest.Preferences, guest.Notes));
        Assert.DoesNotContain("Sessiz", change.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("Gizli", change.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Platin", null, null)]
    [InlineData("", null, null)]
    [InlineData("Vip", "aaaa", null)]
    public void Invalid_values_are_refused(string level, string? prefs, string? notes)
    {
        var guest = NewGuest();
        var tooLong = prefs is null ? null : new string('a', Guest.MaxPreferencesLength + 1);
        Assert.Equal(HotelErrors.GuestProfileInvalid, guest.UpdateProfile(level, tooLong, notes, T.Audit(), T.Now).Error);
        Assert.Equal(HotelErrors.GuestProfileInvalid, guest.UpdateProfile("Vip", null, new string('a', Guest.MaxNotesLength + 1), T.Audit(), T.Now).Error);
        Assert.Equal(HotelErrors.GuestProfileInvalid, guest.UpdateProfile("Vip", "a\u0007b", null, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Anonymization_clears_the_profile_and_blocks_further_updates()
    {
        var guest = NewGuest();
        guest.UpdateProfile("Vvip", "tercih", "not", T.Audit(), T.Now);
        guest.Anonymize(T.Audit(), T.Now);

        Assert.Equal((GuestVipLevel.None, (string?)null, (string?)null), (guest.VipLevel, guest.Preferences, guest.Notes));
        Assert.Equal(HotelErrors.GuestAnonymized, guest.UpdateProfile("Vip", null, null, T.Audit(), T.Now).Error);
    }
}
