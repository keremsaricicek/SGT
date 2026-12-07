using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Rezervasyon garantisi (Spec 068): Depozito ise girişten önce en az o tutarda depozito alınmış olmalıdır.</summary>
public enum GuaranteeKind
{
    None,
    Deposit,
    Card,
    Company,
}

/// <summary>Garanti kuralı; değişmez. Depozito tutarı rezervasyon para biriminde brüt tutardır.</summary>
public sealed record ReservationGuarantee(Guid ReservationId, GuaranteeKind Kind, decimal DepositAmount, AuditContext Audit, DateTimeOffset At)
{
    public static Result<ReservationGuarantee> Create(Guid reservationId, GuaranteeKind kind, decimal depositAmount, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var valid = Enum.IsDefined(kind) && (kind == GuaranteeKind.Deposit ? HotelRules.IsAmount(depositAmount) : depositAmount == 0m);
        return valid ? new ReservationGuarantee(reservationId, kind, depositAmount, audit, at) : HotelErrors.GuaranteeInvalid;
    }

    /// <summary>Alınan depozito (iptal edilmemiş) kuralı karşılıyor mu.</summary>
    public bool IsSatisfiedBy(decimal depositPaid) => Kind != GuaranteeKind.Deposit || depositPaid >= DepositAmount;
}

public enum LinkKind
{
    /// <summary>Bu rezervasyon, RelatedId'li rezervasyonun değiştirilmesiyle doğdu.</summary>
    ModifiedFrom,

    /// <summary>Çoklu oda grubuna üye (RelatedId = grup kimliği).</summary>
    MultiRoom,

    /// <summary>Grup bloğundan alınmış oda (RelatedId = blok kimliği).</summary>
    Block,

    /// <summary>Paket fiyatlı (RelatedId = paket kimliği).</summary>
    Package,
}

/// <summary>Rezervasyonun başka bir kayıtla bağı; değişmez. Rezervasyon başına her tür en çok bir kez.</summary>
public sealed record ReservationLink(Guid ReservationId, LinkKind Kind, Guid RelatedId, AuditContext Audit, DateTimeOffset At);

public enum RoomKeyStatus
{
    Active,
    Cancelled,
}

/// <summary>
/// Oda kartı (Spec 071). Vendor protokolü yalnız kapı kilidi adaptöründedir; burada yalnız adaptörün döndürdüğü referans saklanır.
/// Kart bilgisinin kendisi (kodlanmış veri) saklanmaz.
/// </summary>
public sealed class RoomKey
{
    public const int MaxActivePerStay = 4;

    private readonly List<HotelChange> _pending = [];

    private RoomKey(
        Guid id, TenantId tenantId, Guid reservationId, Guid roomId, DateTimeOffset validFrom, DateTimeOffset validTo, string vendorRef, RoomKeyStatus status, UserId issuedBy,
        DateTimeOffset issuedAt, DateTimeOffset? cancelledAt)
    {
        Id = id;
        TenantId = tenantId;
        ReservationId = reservationId;
        RoomId = roomId;
        ValidFrom = validFrom;
        ValidTo = validTo;
        VendorRef = vendorRef;
        Status = status;
        IssuedBy = issuedBy;
        IssuedAt = issuedAt;
        CancelledAt = cancelledAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid ReservationId { get; }

    public Guid RoomId { get; }

    public DateTimeOffset ValidFrom { get; }

    public DateTimeOffset ValidTo { get; }

    /// <summary>Adaptörün verdiği opak referans (iptal için).</summary>
    public string VendorRef { get; }

    public RoomKeyStatus Status { get; private set; }

    public UserId IssuedBy { get; }

    public DateTimeOffset IssuedAt { get; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<RoomKey> Issue(
        Guid id, TenantId tenantId, Reservation stay, string vendorRef, DateTimeOffset validFrom, DateTimeOffset validTo, int activeKeys, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(stay);
        ArgumentNullException.ThrowIfNull(audit);
        if (stay.Status != ReservationStatus.CheckedIn || stay.RoomId is not { } roomId || activeKeys >= MaxActivePerStay || validTo <= validFrom || string.IsNullOrWhiteSpace(vendorRef))
        {
            return HotelErrors.KeyInvalid;
        }

        var key = new RoomKey(id, tenantId, stay.Id, roomId, validFrom, validTo, vendorRef.Trim(), RoomKeyStatus.Active, audit.Actor, at, null);
        key._pending.Add(HotelChange.Of("KeyIssued", $"oda {roomId} {validFrom:O}/{validTo:O}", audit, at));
        return key;
    }

    public static RoomKey Restore(
        Guid id, TenantId tenantId, Guid reservationId, Guid roomId, DateTimeOffset validFrom, DateTimeOffset validTo, string vendorRef, RoomKeyStatus status, UserId issuedBy,
        DateTimeOffset issuedAt, DateTimeOffset? cancelledAt) =>
        new(id, tenantId, reservationId, roomId, validFrom, validTo, vendorRef, status, issuedBy, issuedAt, cancelledAt);

    /// <summary>İptal; tekrar iptal etkisizdir. deviceConfirmed=false: adaptör iptali doğrulayamadı (elle kontrol gerekir; denetime yazılır).</summary>
    public void Cancel(bool deviceConfirmed, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == RoomKeyStatus.Cancelled)
        {
            return;
        }

        Status = RoomKeyStatus.Cancelled;
        CancelledAt = at;
        _pending.Add(HotelChange.Of("KeyCancelled", deviceConfirmed ? $"anahtar {Id}" : $"anahtar {Id} cihaz iptali doğrulanamadı; elle kontrol", audit, at));
    }

    public void ClearPendingChanges() => _pending.Clear();
}
