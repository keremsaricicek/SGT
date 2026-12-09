using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Domain;

public enum SmokingPreference
{
    NoPreference,
    Smoker,
    NonSmoker,
}

/// <summary>Oyuncu tercih kartı (Spec 026). <see cref="Normalize"/> temizlenmiş kopyayı döner.</summary>
public sealed record PlayerPreferences(string? Drink, string? Table, string? Dealer, SmokingPreference Smoking, string? Notes)
{
    public const int MaxFieldLength = 100;
    public const int MaxNotesLength = 300;

    public static PlayerPreferences Empty { get; } = new(null, null, null, SmokingPreference.NoPreference, null);

    public Result<PlayerPreferences> Normalize()
    {
        var drink = Clean(Drink);
        var table = Clean(Table);
        var dealer = Clean(Dealer);
        var notes = Clean(Notes);
        if (!Enum.IsDefined(Smoking)
            || (drink?.Length ?? 0) > MaxFieldLength || (table?.Length ?? 0) > MaxFieldLength
            || (dealer?.Length ?? 0) > MaxFieldLength || (notes?.Length ?? 0) > MaxNotesLength)
        {
            return PlayerErrors.PreferencesInvalid;
        }

        return new PlayerPreferences(drink, table, dealer, Smoking, notes);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
