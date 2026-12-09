using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Sayaç–sayım farkı eşiği (güvenli varsayılan): |fark| &gt; max(5,00; sayaç farkının %0,5'i). Eşiği aşan sayım uyarı üretir.
/// </summary>
public static class DropVariancePolicy
{
    public const decimal MinimumThreshold = 5m;

    public const decimal Percent = 0.5m;

    public static decimal ThresholdFor(decimal meterDelta) =>
        Math.Max(MinimumThreshold, decimal.Round(Math.Abs(meterDelta) * Percent / 100m, 2, MidpointRounding.AwayFromZero));
}

/// <summary>
/// Slot kumbara (bill box) sayımı; append-only. MeterDrop = sayım anında makinenin drop sayacı, PreviousMeterDrop = önceki geçerli sayımın sayacı
/// (ilk sayımda yok: fark hesaplanmaz, taban kurulur). Variance = sayılan − (MeterDrop − PreviousMeterDrop). Düzeltme yalnız ters kayıtla
/// (<see cref="DropCountReversal"/>); ters kaydı onaylanan sayım sonraki farklarda taban sayılmaz.
/// </summary>
public sealed record SlotDropCount(
    Guid Id, TenantId TenantId, Guid MachineId, string AssetNumber, string Currency, DateOnly BusinessDate, decimal Counted, decimal MeterDrop,
    decimal? PreviousMeterDrop, decimal? Variance, bool OverThreshold, string Note, AuditContext Audit, DateTimeOffset CountedAt)
{
    public decimal? MeterDelta => PreviousMeterDrop is null ? null : MeterDrop - PreviousMeterDrop;

    public static Result<SlotDropCount> Create(
        Guid id, SlotMachine machine, DateOnly businessDate, decimal counted, decimal? previousMeterDrop, string note, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(audit);
        if (id == Guid.Empty || counted < 0 || counted >= Handpay.MaxAmount || decimal.Round(counted, 2) != counted || (note?.Trim().Length ?? 0) > SlotErrors.MaxNoteLength)
        {
            return SlotErrors.InvalidDropCount;
        }

        if (machine.LastMeters is not { } meters)
        {
            return SlotErrors.NoMeterForCount;
        }

        decimal? variance = null;
        var over = false;
        if (previousMeterDrop is { } previous)
        {
            variance = counted - (meters.Drop - previous);
            over = Math.Abs(variance.Value) > DropVariancePolicy.ThresholdFor(meters.Drop - previous);
        }

        return new SlotDropCount(
            id, machine.TenantId, machine.Id, machine.AssetNumber, machine.Currency, businessDate, counted, meters.Drop, previousMeterDrop, variance, over,
            (note ?? string.Empty).Trim(), audit, now);
    }
}

/// <summary>
/// Sayım düzeltmesi (dört göz): orijinal sayıma bağlı, her sayım için tek seferlik ters kayıt isteği. İsteyen onaylayamaz; onaylanınca sayım
/// geçersiz sayılır (orijinal kayıt değişmez).
/// </summary>
public sealed class DropCountReversal
{
    private DropCountReversal(
        Guid id, TenantId tenantId, Guid countId, string note, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        CountId = countId;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid CountId { get; }

    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static Result<DropCountReversal> Request(Guid id, TenantId tenantId, Guid countId, string note, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(note) || note.Trim().Length > SlotErrors.MaxNoteLength)
        {
            return SlotErrors.ReversalNoteRequired;
        }

        return new DropCountReversal(id, tenantId, countId, note.Trim(), audit, now, FourEyesDecision.Request(audit.Actor), null);
    }

    public static DropCountReversal Restore(
        Guid id, TenantId tenantId, Guid countId, string note, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, countId, note, requestAudit, requestedAt, decision, decisionAudit);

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
