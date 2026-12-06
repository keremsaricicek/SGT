using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Supervisor'un makinenin son okuma durumunu düzeltme isteği (dört göz): isteyen kişi onaylayamaz.
/// İstek anındaki makine durumu (son okuma, sayaçlar, eşzamanlılık sürümü) saklanır; onayda makine değiştiyse uygulanmaz (TOCTOU).
/// İstek 24 saat sonra düşer. Okuma kayıtları değişmez; yalnızca makinenin son okuma tabanı güncellenir.
/// </summary>
public sealed class StateCorrection
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private StateCorrection(
        Guid id, TenantId tenantId, Guid machineId, DateTimeOffset newLastReadAt, SlotMeters newMeters, bool supersedesReadings, string note, string reference,
        AuditContext requestAudit, DateTimeOffset requestedAt, MachineSnapshot snapshot, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        MachineId = machineId;
        NewLastReadAt = newLastReadAt;
        NewMeters = newMeters;
        SupersedesReadings = supersedesReadings;
        Note = note;
        Reference = reference;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Snapshot = snapshot;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid MachineId { get; }

    public DateTimeOffset NewLastReadAt { get; }

    public SlotMeters NewMeters { get; }

    /// <summary>Yeni son okuma zamanı kayıtlı okumalardan eskiyse, o okumaları açıkça geçersiz saydığımızın işareti.</summary>
    public bool SupersedesReadings { get; }

    public string Note { get; }

    /// <summary>İsteğin idempotency anahtarı (tenant içinde benzersiz).</summary>
    public string Reference { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public DateTimeOffset ExpiresAt => RequestedAt + Lifetime;

    /// <summary>İstek anındaki makine durumu.</summary>
    public MachineSnapshot Snapshot { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    /// <param name="latestReadingAt">Defterdeki en son okumanın zamanı (yoksa null).</param>
    public static Result<StateCorrection> Request(
        SlotMachine machine, DateTimeOffset? latestReadingAt, DateTimeOffset newLastReadAt, SlotMeters newMeters, bool supersedesReadings, string note,
        string reference, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(newMeters);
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
            return SlotErrors.CorrectionNoteRequired;
        }

        if (!newMeters.IsValid || MeterReadingWindow.Check(newLastReadAt, now).IsFailure)
        {
            return SlotErrors.InvalidCorrectionState;
        }

        if (!supersedesReadings && latestReadingAt is { } latest && newLastReadAt < latest)
        {
            return SlotErrors.CorrectionBeforeLastReading;
        }

        var snapshot = new MachineSnapshot(machine.LastReadAt, machine.LastMeters, machine.Version);
        return new StateCorrection(
            Guid.NewGuid(), machine.TenantId, machine.Id, newLastReadAt, newMeters, supersedesReadings, note.Trim(), reference.Trim(), audit, now, snapshot,
            FourEyesDecision.Request(audit.Actor), null);
    }

    public static StateCorrection Restore(
        Guid id, TenantId tenantId, Guid machineId, DateTimeOffset newLastReadAt, SlotMeters newMeters, bool supersedesReadings, string note, string reference,
        AuditContext requestAudit, DateTimeOffset requestedAt, MachineSnapshot snapshot, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, machineId, newLastReadAt, newMeters, supersedesReadings, note, reference, requestAudit, requestedAt, snapshot, decision, decisionAudit);

    public bool IsExpired(DateTimeOffset now) => now > ExpiresAt;

    /// <summary>
    /// Karar verilebilirlik kontrolü (durumu değiştirmez): bekliyor mu, süresi dolmadı mı, karar veren isteyenden farklı mı.
    /// </summary>
    public Result CanDecide(UserId by, DateTimeOffset now)
    {
        var allowed = Decision.CanDecide(by);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        return IsExpired(now) ? SlotErrors.CorrectionExpired : Result.Success();
    }

    /// <summary>Onaydan hemen önce: makine istek anındaki halinde mi, kayıtlı son okumadan eskiye gidiliyorsa açıkça onaylandı mı.</summary>
    public Result CheckStillApplicable(SlotMachine machine, DateTimeOffset? latestReadingAt)
    {
        ArgumentNullException.ThrowIfNull(machine);
        if (machine.Version != Snapshot.Version || machine.LastReadAt != Snapshot.LastReadAt || machine.LastMeters != Snapshot.LastMeters)
        {
            return SlotErrors.MachineChangedSinceRequest;
        }

        return !SupersedesReadings && latestReadingAt is { } latest && NewLastReadAt < latest ? SlotErrors.CorrectionBeforeLastReading : Result.Success();
    }

    public Result Decide(AuditContext audit, bool approve, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var allowed = CanDecide(audit.Actor, at);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var result = Decision.Decide(audit.Actor, approve, at);
        if (result.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return result;
    }
}

/// <summary>Düzeltme isteği anındaki makine durumu.</summary>
public sealed record MachineSnapshot(DateTimeOffset? LastReadAt, SlotMeters? LastMeters, uint Version);
