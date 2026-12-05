using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Supervisor'un makinenin son okuma durumunu düzeltme isteği (dört göz): isteyen kişi onaylayamaz.
/// Onaylanınca makinenin son okuma zamanı/sayaçları verilen değerlere çekilir; okuma kayıtları değişmez.
/// </summary>
public sealed class StateCorrection
{
    private StateCorrection(
        Guid id, TenantId tenantId, Guid machineId, DateTimeOffset newLastReadAt, SlotMeters newMeters, string note, string reference,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        MachineId = machineId;
        NewLastReadAt = newLastReadAt;
        NewMeters = newMeters;
        Note = note;
        Reference = reference;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid MachineId { get; }

    public DateTimeOffset NewLastReadAt { get; }

    public SlotMeters NewMeters { get; }

    public string Note { get; }

    /// <summary>İsteğin idempotency anahtarı (tenant içinde benzersiz).</summary>
    public string Reference { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static Result<StateCorrection> Request(
        TenantId tenantId, Guid machineId, DateTimeOffset newLastReadAt, SlotMeters newMeters, string note, string reference, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(newMeters);
        ArgumentNullException.ThrowIfNull(audit);
        if (string.IsNullOrWhiteSpace(reference))
        {
            return SlotErrors.ReferenceRequired;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Length > 500)
        {
            return SlotErrors.CorrectionNoteRequired;
        }

        if (!newMeters.IsValid || MeterReadingWindow.Check(newLastReadAt, now).IsFailure)
        {
            return SlotErrors.InvalidCorrectionState;
        }

        return new StateCorrection(
            Guid.NewGuid(), tenantId, machineId, newLastReadAt, newMeters, note.Trim(), reference.Trim(), audit, now, FourEyesDecision.Request(audit.Actor), null);
    }

    public static StateCorrection Restore(
        Guid id, TenantId tenantId, Guid machineId, DateTimeOffset newLastReadAt, SlotMeters newMeters, string note, string reference,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, machineId, newLastReadAt, newMeters, note, reference, requestAudit, requestedAt, decision, decisionAudit);

    /// <summary>Karar verilebilirlik kontrolü (durumu değiştirmez): bekliyor mu, karar veren isteyenden farklı mı.</summary>
    public Result CanDecide(UserId by) => Decision.CanDecide(by);

    public Result Decide(AuditContext audit, bool approve, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var result = Decision.Decide(audit.Actor, approve, at);
        if (result.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return result;
    }
}
