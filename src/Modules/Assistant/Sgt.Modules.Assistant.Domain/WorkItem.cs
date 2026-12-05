using Sgt.BuildingBlocks;

namespace Sgt.Modules.Assistant.Domain;

public enum WorkItemStatus
{
    Open,
    Done,
}

/// <summary>PR iş listesindeki bir iş (Spec 050 KK4-KK5): onaylanan konaklama talebi için karşılama hazırlığı. Kişisel veri taşımaz.</summary>
public sealed class WorkItem
{
    public const string StayArrangement = "StayArrangement";

    private WorkItem(
        Guid id, TenantId tenantId, string kind, Guid sourceId, Guid playerId, DateOnly checkIn, DateOnly checkOut,
        DateTimeOffset createdAt, WorkItemStatus status, UserId? completedBy, DateTimeOffset? completedAt)
    {
        Id = id;
        TenantId = tenantId;
        Kind = kind;
        SourceId = sourceId;
        PlayerId = playerId;
        CheckIn = checkIn;
        CheckOut = checkOut;
        CreatedAt = createdAt;
        Status = status;
        CompletedBy = completedBy;
        CompletedAt = completedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Kind { get; }

    public Guid SourceId { get; }

    public Guid PlayerId { get; }

    public DateOnly CheckIn { get; }

    public DateOnly CheckOut { get; }

    public DateTimeOffset CreatedAt { get; }

    public WorkItemStatus Status { get; private set; }

    public UserId? CompletedBy { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>İş kimliği talep kimliğinden türetilir: bir talep için tek iş (idempotent).</summary>
    public static WorkItem ForApprovedStay(StayRequest stay, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(stay);
        return new WorkItem(stay.Id, stay.TenantId, StayArrangement, stay.Id, stay.PlayerId, stay.CheckIn, stay.CheckOut, at, WorkItemStatus.Open, null, null);
    }

    public static WorkItem Restore(
        Guid id, TenantId tenantId, string kind, Guid sourceId, Guid playerId, DateOnly checkIn, DateOnly checkOut,
        DateTimeOffset createdAt, WorkItemStatus status, UserId? completedBy, DateTimeOffset? completedAt) =>
        new(id, tenantId, kind, sourceId, playerId, checkIn, checkOut, createdAt, status, completedBy, completedAt);

    public Result Complete(UserId by, DateTimeOffset at)
    {
        if (Status == WorkItemStatus.Done)
        {
            return AssistantErrors.WorkItemAlreadyDone;
        }

        Status = WorkItemStatus.Done;
        CompletedBy = by;
        CompletedAt = at;
        return Result.Success();
    }
}
