using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Sayaç düzeltmesi: okumalar değişmez; yanlış girilmiş bir iş gününün rakamları, farkı (eksi olabilir) taşıyan
/// ayrı bir kayıtla düzeltilir. Performans hesabı okuma farklarına bu kayıtları ekler.
/// </summary>
public sealed record MeterAdjustment(
    Guid Id, TenantId TenantId, Guid MachineId, DateOnly BusinessDate, SlotMeters Delta, string Note, string Reference, AuditContext Audit, DateTimeOffset At)
{
    public static Result<MeterAdjustment> Create(
        TenantId tenantId, Guid machineId, DateOnly businessDate, SlotMeters delta, string note, string reference, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(delta);
        ArgumentNullException.ThrowIfNull(audit);
        if (string.IsNullOrWhiteSpace(reference))
        {
            return SlotErrors.ReferenceRequired;
        }

        if (reference.Trim().Length > SlotErrors.MaxReferenceLength)
        {
            return SlotErrors.ReferenceTooLong;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Length > 500)
        {
            return SlotErrors.AdjustmentNoteRequired;
        }

        if (delta.IsZero || !delta.IsValidDelta)
        {
            return SlotErrors.AdjustmentEmpty;
        }

        return new MeterAdjustment(Guid.NewGuid(), tenantId, machineId, businessDate, delta, note.Trim(), reference.Trim(), audit, at);
    }
}
