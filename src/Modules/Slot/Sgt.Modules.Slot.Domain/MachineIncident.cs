using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

public enum IncidentKind
{
    Fault,
    Maintenance,
}

/// <summary>Arıza veya bakım kaydı: açılır, çözümle kapanır. Açıklamaya kişisel veri yazılmaz.</summary>
public sealed class MachineIncident
{
    private MachineIncident(Guid id, TenantId tenantId, Guid machineId, IncidentKind kind, string description, DateTimeOffset openedAt, string reference, AuditContext openedBy)
    {
        Id = id;
        TenantId = tenantId;
        MachineId = machineId;
        Kind = kind;
        Description = description;
        OpenedAt = openedAt;
        Reference = reference;
        OpenedBy = openedBy;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid MachineId { get; }

    public IncidentKind Kind { get; }

    public string Description { get; }

    public DateTimeOffset OpenedAt { get; }

    /// <summary>Açma isteğinin idempotency anahtarı (tenant içinde benzersiz).</summary>
    public string Reference { get; }

    public AuditContext OpenedBy { get; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public string? Resolution { get; private set; }

    public AuditContext? ClosedBy { get; private set; }

    public bool IsOpen => ClosedAt is null;

    public static Result<MachineIncident> Open(
        TenantId tenantId, Guid machineId, IncidentKind kind, string description, string reference, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (string.IsNullOrWhiteSpace(reference))
        {
            return SlotErrors.ReferenceRequired;
        }

        if (reference.Trim().Length > SlotErrors.MaxReferenceLength)
        {
            return SlotErrors.ReferenceTooLong;
        }

        if (!Enum.IsDefined(kind) || string.IsNullOrWhiteSpace(description) || description.Length > 500)
        {
            return SlotErrors.InvalidIncident;
        }

        return new MachineIncident(Guid.NewGuid(), tenantId, machineId, kind, description.Trim(), at, reference.Trim(), audit);
    }

    public static MachineIncident Restore(
        Guid id, TenantId tenantId, Guid machineId, IncidentKind kind, string description, DateTimeOffset openedAt, string reference, AuditContext openedBy,
        DateTimeOffset? closedAt, string? resolution, AuditContext? closedBy) =>
        new(id, tenantId, machineId, kind, description, openedAt, reference, openedBy) { ClosedAt = closedAt, Resolution = resolution, ClosedBy = closedBy };

    public Result Close(string resolution, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return SlotErrors.IncidentAlreadyClosed;
        }

        if (string.IsNullOrWhiteSpace(resolution) || resolution.Length > 500)
        {
            return SlotErrors.ResolutionRequired;
        }

        ClosedAt = at;
        Resolution = resolution.Trim();
        ClosedBy = audit;
        return Result.Success();
    }
}
