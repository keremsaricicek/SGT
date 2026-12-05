using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum GuestDocumentType
{
    Passport,
    NationalId,
    DriverLicense,
    Other,
}

/// <summary>Misafir (Spec 041 KK3). Belge numarası ve telefon kişisel veridir: depolamada şifrelenir, denetim özetine girmez.</summary>
public sealed class Guest
{
    private readonly List<HotelChange> _pending = [];

    private Guest(
        Guid id, TenantId tenantId, string firstName, string lastName, string nationality, DateOnly? birthDate, GuestDocumentType documentType, string documentNumber, string? phone, Guid? playerId)
    {
        Id = id;
        TenantId = tenantId;
        FirstName = firstName;
        LastName = lastName;
        Nationality = nationality;
        BirthDate = birthDate;
        DocumentType = documentType;
        DocumentNumber = documentNumber;
        Phone = phone;
        PlayerId = playerId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string FirstName { get; }

    public string LastName { get; }

    public string Nationality { get; }

    public DateOnly? BirthDate { get; }

    public GuestDocumentType DocumentType { get; }

    public string DocumentNumber { get; }

    public string? Phone { get; }

    /// <summary>Bağlı casino oyuncusu (Spec 044); yoksa null.</summary>
    public Guid? PlayerId { get; private set; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<Guest> Register(
        Guid id, TenantId tenantId, string firstName, string lastName, string nationality, DateOnly? birthDate, string documentType, string documentNumber, string? phone,
        DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var first = (firstName ?? string.Empty).Trim();
        var last = (lastName ?? string.Empty).Trim();
        var nat = (nationality ?? string.Empty).Trim().ToUpperInvariant();
        var number = (documentNumber ?? string.Empty).Trim();
        var phoneClean = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        if (first.Length is 0 or > 100 || last.Length is 0 or > 100 || nat.Length != 2 || !nat.All(char.IsAsciiLetterUpper) || number.Length is 0 or > 50
            || !Enum.TryParse<GuestDocumentType>(documentType, true, out var type) || !Enum.IsDefined(type)
            || phoneClean is { Length: > 30 } || (birthDate is { } birth && (birth > today || birth < today.AddYears(-130))))
        {
            return HotelErrors.GuestInvalid;
        }

        var guest = new Guest(id, tenantId, first, last, nat, birthDate, type, number, phoneClean, null);
        guest._pending.Add(HotelChange.Of("GuestRegistered", $"misafir {id}", audit, at));
        return guest;
    }

    public static Guest Restore(
        Guid id, TenantId tenantId, string firstName, string lastName, string nationality, DateOnly? birthDate, GuestDocumentType documentType, string documentNumber, string? phone, Guid? playerId) =>
        new(id, tenantId, firstName, lastName, nationality, birthDate, documentType, documentNumber, phone, playerId);

    /// <summary>Aynı kişisel veri mi (idempotent tekrar için).</summary>
    public bool Matches(string firstName, string lastName, string nationality, DateOnly? birthDate, string documentType, string documentNumber, string? phone) =>
        FirstName == (firstName ?? string.Empty).Trim() && LastName == (lastName ?? string.Empty).Trim()
        && string.Equals(Nationality, (nationality ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) && BirthDate == birthDate
        && string.Equals(DocumentType.ToString(), documentType?.Trim(), StringComparison.OrdinalIgnoreCase) && DocumentNumber == (documentNumber ?? string.Empty).Trim()
        && Phone == (string.IsNullOrWhiteSpace(phone) ? null : phone.Trim());

    public void ClearPendingChanges() => _pending.Clear();

    /// <summary>Oyuncu bağlantısı (Spec 044 KK1).</summary>
    public Result LinkPlayer(Guid playerId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (PlayerId is not null)
        {
            return PlayerId == playerId ? Result.Success() : HotelErrors.GuestAlreadyLinked;
        }

        PlayerId = playerId;
        _pending.Add(HotelChange.Of("GuestPlayerLinked", $"misafir {Id} oyuncu {playerId} (belge eşleşti)", audit, at));
        return Result.Success();
    }
}
