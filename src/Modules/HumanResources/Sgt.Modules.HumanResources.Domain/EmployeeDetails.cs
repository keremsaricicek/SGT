using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Personelin kişisel bilgileri. <see cref="Normalize"/> kurallara uygun, temizlenmiş kopyayı döner.</summary>
public sealed record EmployeeDetails(
    string FirstName,
    string LastName,
    DateOnly BirthDate,
    string Nationality,
    IdentityDocumentType DocumentType,
    string DocumentNumber,
    string? Phone)
{
    public const int MinimumAge = 18;
    private const int MaxNameLength = 100;

    /// <summary>Ekranda gösterilecek belge numarası: yalnızca son 4 hane.</summary>
    public string MaskedDocumentNumber =>
        DocumentNumber.Length <= 4 ? new string('*', DocumentNumber.Length) : $"****{DocumentNumber[^4..]}";

    public Result<EmployeeDetails> Normalize(DateOnly today)
    {
        var first = FirstName?.Trim() ?? string.Empty;
        var last = LastName?.Trim() ?? string.Empty;
        if (first.Length == 0 || last.Length == 0 || first.Length > MaxNameLength || last.Length > MaxNameLength)
        {
            return HrErrors.NameRequired;
        }

        var nationality = Nationality?.Trim().ToUpperInvariant() ?? string.Empty;
        if (nationality.Length != 2 || !nationality.All(char.IsAsciiLetterUpper))
        {
            return HrErrors.InvalidNationality;
        }

        if (!Enum.IsDefined(DocumentType))
        {
            return HrErrors.DocumentRequired;
        }

        var document = IdentityNumber.Normalize(DocumentNumber);
        if (document.Length == 0 || document.Length > 30)
        {
            return HrErrors.DocumentRequired;
        }

        if (BirthDate.AddYears(MinimumAge) > today)
        {
            return HrErrors.Underage;
        }

        var phone = string.IsNullOrWhiteSpace(Phone) ? null : Phone.Trim();
        return this with { FirstName = first, LastName = last, Nationality = nationality, DocumentNumber = document, Phone = phone };
    }
}

/// <summary>Kimlik belgesi numarası normalleştirme (personel ve kara liste aynı kuralı kullanır; kör indeks eşleşmesi için).</summary>
public static class IdentityNumber
{
    public static string Normalize(string? number) => new string((number ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();

    public static string Mask(string number) => number.Length <= 4 ? new string('*', number.Length) : $"****{number[^4..]}";
}
