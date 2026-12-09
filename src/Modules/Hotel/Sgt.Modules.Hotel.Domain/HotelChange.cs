using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Aggregate'te olan bir adım; UnitOfWork bunu denetim olayına çevirir. Detail kişisel veri içermez.</summary>
public sealed record HotelChange(Guid Id, string Kind, string Detail, AuditContext Audit, DateTimeOffset At)
{
    public static HotelChange Of(string kind, string detail, AuditContext audit, DateTimeOffset at) => new(Guid.NewGuid(), kind, detail, audit, at);
}

/// <summary>Paylaşılan doğrulamalar: para, vergi, kod.</summary>
public static class HotelRules
{
    private static readonly System.Text.RegularExpressions.Regex CodeFormat =
        new("^[A-Za-z0-9][A-Za-z0-9-]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>Tek kalem/ödeme üst sınırı (kolon numeric(18,2) taşmasın; makul tavan). Aşan tutar doğrulama hatasıdır (400), DB hatası (500) değil.</summary>
    public const decimal MaxAmount = 100_000_000m;

    public static bool IsAmount(decimal amount) => amount > 0 && amount <= MaxAmount && decimal.Round(amount, 2) == amount;

    public static bool IsTaxRate(decimal rate) => rate is >= 0 and <= 100 && decimal.Round(rate, 2) == rate;

    public static Result<string> Code(string? code, int maxLength)
    {
        var clean = (code ?? string.Empty).Trim();
        return clean.Length == 0 || clean.Length > maxLength || !CodeFormat.IsMatch(clean) ? HotelErrors.CodeInvalid : clean;
    }

    public static Result<string> Name(string? name)
    {
        var clean = (name ?? string.Empty).Trim();
        return clean.Length is 0 or > 100 ? HotelErrors.NameRequired : clean;
    }

    public static Result<string> Currency(string? currency)
    {
        var clean = (currency ?? string.Empty).Trim().ToUpperInvariant();
        return SupportedCurrencies.IsSupported(clean) ? clean : HotelErrors.UnsupportedCurrency;
    }

    /// <summary>Brüt (KDV dahil) tutardan vergi: brüt − brüt/(1+oran), 2 ondalık, AwayFromZero.</summary>
    public static decimal TaxOf(decimal gross, decimal taxRatePercent) =>
        decimal.Round(gross - (gross / (1m + (taxRatePercent / 100m))), 2, MidpointRounding.AwayFromZero);
}
