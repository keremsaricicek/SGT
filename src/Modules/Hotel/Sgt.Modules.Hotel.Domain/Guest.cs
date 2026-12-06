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

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    public string Nationality { get; }

    public DateOnly? BirthDate { get; private set; }

    public GuestDocumentType DocumentType { get; }

    public string DocumentNumber { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>Anonimleştirme anı (Spec 054); dolu ise kişisel alanlar geri döndürülemez biçimde değişmiştir.</summary>
    public DateTimeOffset? AnonymizedAt { get; private set; }

    public bool IsAnonymized => AnonymizedAt is not null;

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
        Guid id, TenantId tenantId, string firstName, string lastName, string nationality, DateOnly? birthDate, GuestDocumentType documentType, string documentNumber, string? phone, Guid? playerId,
        DateTimeOffset? anonymizedAt = null)
    {
        var guest = new Guest(id, tenantId, firstName, lastName, nationality, birthDate, documentType, documentNumber, phone, playerId) { AnonymizedAt = anonymizedAt };
        return guest;
    }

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

    /// <summary>
    /// Kişisel alanları geri döndürülemez biçimde <c>ANON-&lt;kısa kimlik&gt;</c> ile değiştirir (Spec 054 KK1). Kimlik, oyuncu bağı ve uyruk kalır (rezervasyon/folio bütünlüğü).
    /// Belge numarası kimliğe bağlı üretilir: kör indeks benzersizliği bozulmaz. Tekrar çağrı etkisizdir.
    /// </summary>
    public Result Anonymize(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (IsAnonymized)
        {
            return Result.Success();
        }

        var tag = $"ANON-{Id:N}"[..13];
        FirstName = "ANON";
        LastName = tag;
        BirthDate = null;
        DocumentNumber = $"ANON-{Id:N}";
        Phone = null;
        AnonymizedAt = at;
        _pending.Add(HotelChange.Of("GuestAnonymized", $"misafir {Id}", audit, at));
        return Result.Success();
    }
}
