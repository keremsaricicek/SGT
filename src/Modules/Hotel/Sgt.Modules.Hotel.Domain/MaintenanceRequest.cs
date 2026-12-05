using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum MaintenancePriority
{
    Low,
    Normal,
    High,
    Urgent,
}

public enum MaintenanceStatus
{
    Open,
    InProgress,
    Resolved,
}

/// <summary>Bakım talebi (Spec 043 KK2): oda veya alan etiketi; OutOfOrder ise oda satışa kapanır. Açıklamaya kişisel/sağlık verisi yazılmaz.</summary>
public sealed class MaintenanceRequest
{
    private readonly List<HotelChange> _pending = [];

    private MaintenanceRequest(
        Guid id, TenantId tenantId, Guid? roomId, string? areaLabel, string description, MaintenancePriority priority, bool outOfOrder, MaintenanceStatus status, UserId createdBy, DateTimeOffset createdAt,
        DateTimeOffset? resolvedAt)
    {
        Id = id;
        TenantId = tenantId;
        RoomId = roomId;
        AreaLabel = areaLabel;
        Description = description;
        Priority = priority;
        OutOfOrder = outOfOrder;
        Status = status;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        ResolvedAt = resolvedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid? RoomId { get; }

    public string? AreaLabel { get; }

    public string Description { get; }

    public MaintenancePriority Priority { get; }

    public bool OutOfOrder { get; }

    public MaintenanceStatus Status { get; private set; }

    public UserId CreatedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<MaintenanceRequest> Create(
        Guid id, TenantId tenantId, Guid? roomId, string? areaLabel, string? description, MaintenancePriority priority, bool outOfOrder, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var area = (areaLabel ?? string.Empty).Trim();
        var text = (description ?? string.Empty).Trim();
        if ((roomId is null && area.Length == 0) || area.Length > 100 || text.Length is 0 or > 500 || !Enum.IsDefined(priority) || (outOfOrder && roomId is null))
        {
            return HotelErrors.MaintenanceInvalid;
        }

        var request = new MaintenanceRequest(id, tenantId, roomId, area.Length == 0 ? null : area, text, priority, outOfOrder, MaintenanceStatus.Open, audit.Actor, at, null);
        request._pending.Add(HotelChange.Of("MaintenanceOpened", $"{priority}{(outOfOrder ? " OutOfOrder" : string.Empty)}", audit, at));
        return request;
    }

    public static MaintenanceRequest Restore(
        Guid id, TenantId tenantId, Guid? roomId, string? areaLabel, string description, MaintenancePriority priority, bool outOfOrder, MaintenanceStatus status, UserId createdBy, DateTimeOffset createdAt,
        DateTimeOffset? resolvedAt) => new(id, tenantId, roomId, areaLabel, description, priority, outOfOrder, status, createdBy, createdAt, resolvedAt);

    public Result Start(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != MaintenanceStatus.Open)
        {
            return HotelErrors.MaintenanceStatus;
        }

        Status = MaintenanceStatus.InProgress;
        _pending.Add(HotelChange.Of("MaintenanceStarted", string.Empty, audit, at));
        return Result.Success();
    }

    public Result Resolve(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == MaintenanceStatus.Resolved)
        {
            return HotelErrors.MaintenanceStatus;
        }

        Status = MaintenanceStatus.Resolved;
        ResolvedAt = at;
        _pending.Add(HotelChange.Of("MaintenanceResolved", string.Empty, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
