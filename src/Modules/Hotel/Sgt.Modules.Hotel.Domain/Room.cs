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

    private Room(Guid id, TenantId tenantId, string number, int floor, Guid roomTypeId, HousekeepingStatus status, UserId? statusBy, bool active = true)
    {
        Active = active;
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

    public string Number { get; private set; }

    public int Floor { get; private set; }

    /// <summary>Pasif oda satılmaz ve girişe uygun değildir (Spec 063).</summary>
    public bool Active { get; private set; }

    public Guid RoomTypeId { get; }

    public HousekeepingStatus Status { get; private set; }

    /// <summary>Durumu son değiştiren kullanıcı (denetleme ayrımı için).</summary>
    public UserId? StatusBy { get; private set; }

    public bool IsSellable => Active && Status is HousekeepingStatus.Clean or HousekeepingStatus.Inspected;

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

    public static Room Restore(Guid id, TenantId tenantId, string number, int floor, Guid roomTypeId, HousekeepingStatus status, UserId? statusBy, bool active = true) =>
        new(id, tenantId, number, floor, roomTypeId, status, statusBy, active);

    /// <summary>Numara ve kat düzenlenir (Spec 063); oda tipi değişmez. Numara tekilliği handler'da denetlenir.</summary>
    public Result Update(string number, int floor, AuditContext audit, DateTimeOffset at)
    {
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

        if (code.Value != Number || floor != Floor)
        {
            _pending.Add(HotelChange.Of("RoomUpdated", $"{Number} kat {Floor} → {code.Value} kat {floor}", audit, at));
            Number = code.Value;
            Floor = floor;
        }

        return Result.Success();
    }

    /// <summary>Pasife alma; dolu oda denetimi handler'dadır.</summary>
    public void Deactivate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Active)
        {
            Active = false;
            _pending.Add(HotelChange.Of("RoomDeactivated", Number, audit, at));
        }
    }

    public void Activate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!Active)
        {
            Active = true;
            _pending.Add(HotelChange.Of("RoomActivated", Number, audit, at));
        }
    }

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

    /// <summary>Dirty→Cleaning (Spec 043 KK1).</summary>
    public Result StartCleaning(AuditContext audit, DateTimeOffset at) => Move(HousekeepingStatus.Dirty, HousekeepingStatus.Cleaning, "CleaningStarted", audit, at);

    /// <summary>Cleaning→Clean; temizleyen kaydedilir (denetleyen farklı olmalı).</summary>
    public Result FinishCleaning(AuditContext audit, DateTimeOffset at) => Move(HousekeepingStatus.Cleaning, HousekeepingStatus.Clean, "CleaningFinished", audit, at);

    /// <summary>Clean→Inspected; denetleyen odayı Clean yapan kullanıcıdan farklı olmalıdır.</summary>
    public Result Inspect(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != HousekeepingStatus.Clean)
        {
            return HotelErrors.InvalidRoomTransition;
        }

        if (StatusBy == audit.Actor)
        {
            return HotelErrors.InspectorMustDiffer;
        }

        return Move(HousekeepingStatus.Clean, HousekeepingStatus.Inspected, "Inspected", audit, at);
    }

    /// <summary>Bakım talebi odayı satışa kapatır (dolu oda denetimini çağıran yapar). Zaten kapalıysa etkisizdir.</summary>
    public void TakeOutOfOrder(string detail, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != HousekeepingStatus.OutOfOrder)
        {
            Status = HousekeepingStatus.OutOfOrder;
            StatusBy = audit.Actor;
            _pending.Add(HotelChange.Of("RoomOutOfOrder", detail, audit, at));
        }
    }

    /// <summary>Bakım çözülünce oda Dirty olarak envantere döner.</summary>
    public void ReturnToService(string detail, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == HousekeepingStatus.OutOfOrder)
        {
            Status = HousekeepingStatus.Dirty;
            StatusBy = audit.Actor;
            _pending.Add(HotelChange.Of("RoomReturned", detail, audit, at));
        }
    }

    private Result Move(HousekeepingStatus from, HousekeepingStatus to, string kind, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != from)
        {
            return HotelErrors.InvalidRoomTransition;
        }

        Status = to;
        StatusBy = audit.Actor;
        _pending.Add(HotelChange.Of(kind, Number, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
