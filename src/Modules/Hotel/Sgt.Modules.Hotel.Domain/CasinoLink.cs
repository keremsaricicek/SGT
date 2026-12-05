using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Loyalty'den gelen oda comp hakkı (Spec 044 KK3). Yalnız eklenir; kimlik CompId'dir.</summary>
public sealed record RoomCompGrant(TenantId TenantId, Guid CompId, Guid PlayerId, Money Amount, DateTimeOffset GrantedAt);

public enum UnmatchedStatus
{
    Pending,
    Assigned,
    Rejected,
}

/// <summary>
/// F&amp;B oda hesabı isteği bir folioya yazılamadı (Spec 044 KK5): kaybolmaz, yetkili foliya atar veya reddeder.
/// Reason: NoStay, FolioClosed, RateMissing, Invalid. Para birimi geçersizse Currency "XXX" olur ve kayıt doğrudan Rejected doğar.
/// </summary>
public sealed class UnmatchedRoomCharge
{
    private readonly List<HotelChange> _pending = [];

    private UnmatchedRoomCharge(
        Guid paymentId, TenantId tenantId, Guid tabId, string roomReference, string currency, decimal amount, string reason, UnmatchedStatus status, DateTimeOffset receivedAt,
        Guid? assignedReservationId, string? note, AuditContext receivedAudit)
    {
        Id = paymentId;
        TenantId = tenantId;
        TabId = tabId;
        RoomReference = roomReference;
        Currency = currency;
        Amount = amount;
        Reason = reason;
        Status = status;
        ReceivedAt = receivedAt;
        AssignedReservationId = assignedReservationId;
        Note = note;
        ReceivedAudit = receivedAudit;
    }

    /// <summary>F&amp;B ödeme kimliği.</summary>
    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid TabId { get; }

    public string RoomReference { get; }

    public string Currency { get; }

    public decimal Amount { get; }

    public string Reason { get; }

    public UnmatchedStatus Status { get; private set; }

    public DateTimeOffset ReceivedAt { get; }

    public Guid? AssignedReservationId { get; private set; }

    public string? Note { get; private set; }

    public AuditContext ReceivedAudit { get; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static UnmatchedRoomCharge Receive(
        Guid paymentId, TenantId tenantId, Guid tabId, string? roomReference, string? currency, decimal amount, string reason, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        var room = (roomReference ?? string.Empty).Trim();
        var invalid = !SupportedCurrencies.IsSupported(cur) || !HotelRules.IsAmount(amount) || amount >= 1_000_000_000_000_000m;
        var charge = new UnmatchedRoomCharge(
            paymentId, tenantId, tabId, room.Length > 50 ? room[..50] : room, invalid ? "XXX" : cur, invalid ? 0m : amount, invalid ? "Invalid" : reason,
            invalid ? UnmatchedStatus.Rejected : UnmatchedStatus.Pending, at, null, invalid ? "Geçersiz para birimi veya tutar" : null, audit);
        charge._pending.Add(HotelChange.Of("UnmatchedChargeReceived", $"{charge.Reason} {charge.Status}", audit, at));
        return charge;
    }

    public static UnmatchedRoomCharge Restore(
        Guid paymentId, TenantId tenantId, Guid tabId, string roomReference, string currency, decimal amount, string reason, UnmatchedStatus status, DateTimeOffset receivedAt,
        Guid? assignedReservationId, string? note, AuditContext receivedAudit) =>
        new(paymentId, tenantId, tabId, roomReference, currency, amount, reason, status, receivedAt, assignedReservationId, note, receivedAudit);

    public Result Assign(Guid reservationId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != UnmatchedStatus.Pending)
        {
            return HotelErrors.UnmatchedStatus;
        }

        Status = UnmatchedStatus.Assigned;
        AssignedReservationId = reservationId;
        _pending.Add(HotelChange.Of("UnmatchedChargeAssigned", $"rezervasyon {reservationId}", audit, at));
        return Result.Success();
    }

    public Result Reject(string? note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var text = (note ?? string.Empty).Trim();
        if (text.Length is 0 or > 500)
        {
            return HotelErrors.NoteRequired;
        }

        if (Status != UnmatchedStatus.Pending)
        {
            return HotelErrors.UnmatchedStatus;
        }

        Status = UnmatchedStatus.Rejected;
        Note = text;
        _pending.Add(HotelChange.Of("UnmatchedChargeRejected", string.Empty, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
