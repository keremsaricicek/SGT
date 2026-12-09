using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum HousekeepingTaskKind
{
    Cleaning,
    Inspection,
    Turndown,
    DeepClean,
}

public enum HousekeepingTaskStatus
{
    Assigned,
    InProgress,
    Done,
    Cancelled,
}

/// <summary>Kat hizmetleri görevi (Spec 074): odaya, bir kullanıcıya atanır. Oda durumunu değiştirmez (o, temizlik adımlarıyla ayrıca yapılır). Notta kişisel/sağlık verisi yazılmaz.</summary>
public sealed class HousekeepingTask
{
    public const int MaxNote = 200;

    private readonly List<HotelChange> _pending = [];

    private HousekeepingTask(
        Guid id, TenantId tenantId, Guid roomId, UserId assignedTo, HousekeepingTaskKind kind, string? note, HousekeepingTaskStatus status, UserId createdBy, DateTimeOffset createdAt,
        DateTimeOffset? completedAt)
    {
        Id = id;
        TenantId = tenantId;
        RoomId = roomId;
        AssignedTo = assignedTo;
        Kind = kind;
        Note = note;
        Status = status;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        CompletedAt = completedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid RoomId { get; }

    public UserId AssignedTo { get; }

    public HousekeepingTaskKind Kind { get; }

    public string? Note { get; }

    public HousekeepingTaskStatus Status { get; private set; }

    public UserId CreatedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public bool IsOpen => Status is HousekeepingTaskStatus.Assigned or HousekeepingTaskStatus.InProgress;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<HousekeepingTask> Assign(Guid id, TenantId tenantId, Room room, UserId assignedTo, HousekeepingTaskKind kind, string? note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(audit);
        var text = (note ?? string.Empty).Trim();
        if (!Enum.IsDefined(kind) || text.Length > MaxNote)
        {
            return HotelErrors.TaskInvalid;
        }

        var task = new HousekeepingTask(id, tenantId, room.Id, assignedTo, kind, text.Length == 0 ? null : text, HousekeepingTaskStatus.Assigned, audit.Actor, at, null);
        task._pending.Add(HotelChange.Of("TaskAssigned", $"oda {room.Number} {kind}", audit, at));
        return task;
    }

    public static HousekeepingTask Restore(
        Guid id, TenantId tenantId, Guid roomId, UserId assignedTo, HousekeepingTaskKind kind, string? note, HousekeepingTaskStatus status, UserId createdBy, DateTimeOffset createdAt,
        DateTimeOffset? completedAt) =>
        new(id, tenantId, roomId, assignedTo, kind, note, status, createdBy, createdAt, completedAt);

    public bool Matches(Guid roomId, UserId assignedTo, HousekeepingTaskKind kind, string? note) =>
        RoomId == roomId && AssignedTo == assignedTo && Kind == kind && Note == (string.IsNullOrWhiteSpace(note) ? null : note.Trim());

    public Result Start(AuditContext audit, DateTimeOffset at) => Move(HousekeepingTaskStatus.Assigned, HousekeepingTaskStatus.InProgress, "TaskStarted", audit, at);

    /// <summary>Atanmış görev doğrudan da tamamlanabilir (kısa işler).</summary>
    public Result Complete(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.TaskTransitionInvalid;
        }

        Status = HousekeepingTaskStatus.Done;
        CompletedAt = at;
        _pending.Add(HotelChange.Of("TaskDone", Id.ToString(), audit, at));
        return Result.Success();
    }

    public Result Cancel(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.TaskTransitionInvalid;
        }

        Status = HousekeepingTaskStatus.Cancelled;
        CompletedAt = at;
        _pending.Add(HotelChange.Of("TaskCancelled", Id.ToString(), audit, at));
        return Result.Success();
    }

    private Result Move(HousekeepingTaskStatus from, HousekeepingTaskStatus to, string kind, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != from)
        {
            return HotelErrors.TaskTransitionInvalid;
        }

        Status = to;
        _pending.Add(HotelChange.Of(kind, Id.ToString(), audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
