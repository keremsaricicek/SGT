using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Oda temizlik/satış durumu (Spec 043 KK1). OutOfOrder'a yalnız bakım talebi geçirir.</summary>
public enum HousekeepingStatus
{
    Dirty,
    Cleaning,
    Clean,
    Inspected,
    OutOfOrder,
}

/// <summary>Fiziksel oda (Spec 041 KK2). Doluluk, Giriş yapmış rezervasyondan türetilir.</summary>
public sealed class Room
{
    private readonly List<HotelChange> _pending = [];

    private Room(Guid id, TenantId tenantId, string number, int floor, Guid roomTypeId, HousekeepingStatus status, UserId? statusBy)
    {
        Id = id;
        TenantId = tenantId;
        Number = number;
        Floor = floor;
        RoomTypeId = roomTypeId;
        Status = status;
        StatusBy = statusBy;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Number { get; }

    public int Floor { get; }

    public Guid RoomTypeId { get; }

    public HousekeepingStatus Status { get; private set; }

    /// <summary>Durumu son değiştiren kullanıcı (denetleme ayrımı için).</summary>
    public UserId? StatusBy { get; private set; }

    public bool IsSellable => Status is HousekeepingStatus.Clean or HousekeepingStatus.Inspected;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<Room> Define(Guid id, TenantId tenantId, string number, int floor, RoomType type, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(audit);
        var code = HotelRules.Code(number, 10);
        if (code.IsFailure)
        {
            return code.Error;
        }

        if (floor is < -5 or > 200)
        {
            return HotelErrors.InvalidFloor;
        }

        var room = new Room(id, tenantId, code.Value, floor, type.Id, HousekeepingStatus.Dirty, null);
        room._pending.Add(HotelChange.Of("RoomDefined", $"{room.Number} kat {floor} {type.Code}", audit, at));
        return room;
    }

    public static Room Restore(Guid id, TenantId tenantId, string number, int floor, Guid roomTypeId, HousekeepingStatus status, UserId? statusBy) =>
        new(id, tenantId, number, floor, roomTypeId, status, statusBy);

    /// <summary>Çıkış sonrası oda kirlenir (Spec 042 KK7). OutOfOrder değişmez.</summary>
    public void MarkDirty(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status is HousekeepingStatus.Clean or HousekeepingStatus.Inspected)
        {
            Status = HousekeepingStatus.Dirty;
            StatusBy = audit.Actor;
            _pending.Add(HotelChange.Of("RoomDirty", $"{Number} çıkış sonrası", audit, at));
        }
    }

    public void ClearPendingChanges() => _pending.Clear();
}
