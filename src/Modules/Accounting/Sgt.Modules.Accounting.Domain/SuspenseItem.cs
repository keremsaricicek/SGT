using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

public enum SuspenseReason
{
    Unmapped,
    AccountInvalid,
    RateMissing,
    PeriodClosed,
    InvalidAmount,
    UnsupportedCurrency,
    IdConflict,
}

public enum SuspenseStatus
{
    Open,
    Resolved,
}

/// <summary>
/// Yevmiyeye çevrilemeyen kaynak olay (Spec 035 KK5). Olay kaybolmaz; neden ile görünür kalır. Tutar/anahtar değişmez, yalnız Open → Resolved.
/// SourceEventId + Seq kaynak olay içindeki sıradır (tek olay birden çok gerçek üretebilir).
/// </summary>
public sealed class SuspenseItem
{
    private SuspenseItem(
        Guid id, TenantId tenantId, Guid sourceEventId, int seq, string sourceKey, string currency, decimal amount, string description, DateTimeOffset occurredAt,
        SuspenseReason reason, AuditContext audit, DateTimeOffset recordedAt, SuspenseStatus status, Guid? journalId, AuditContext? resolveAudit, DateTimeOffset? resolvedAt)
    {
        Id = id;
        TenantId = tenantId;
        SourceEventId = sourceEventId;
        Seq = seq;
        SourceKey = sourceKey;
        Currency = currency;
        Amount = amount;
        Description = description;
        OccurredAt = occurredAt;
        Reason = reason;
        Audit = audit;
        RecordedAt = recordedAt;
        Status = status;
        JournalId = journalId;
        ResolveAudit = resolveAudit;
        ResolvedAt = resolvedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid SourceEventId { get; }

    public int Seq { get; }

    public string SourceKey { get; }

    public string Currency { get; }

    public decimal Amount { get; }

    public string Description { get; }

    public DateTimeOffset OccurredAt { get; }

    /// <summary>Son denemenin nedeni (yeniden denemede güncellenmez; çözülünce kayıt kapanır).</summary>
    public SuspenseReason Reason { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset RecordedAt { get; }

    public SuspenseStatus Status { get; private set; }

    public Guid? JournalId { get; private set; }

    public AuditContext? ResolveAudit { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool IsOpen => Status == SuspenseStatus.Open;

    public static SuspenseItem Record(
        Guid id, TenantId tenantId, Guid sourceEventId, int seq, string sourceKey, string currency, decimal amount, string description, DateTimeOffset occurredAt,
        SuspenseReason reason, AuditContext audit, DateTimeOffset at) =>
        new(id, tenantId, sourceEventId, seq, sourceKey, currency, amount, description, occurredAt, reason, audit, at, SuspenseStatus.Open, null, null, null);

    public static SuspenseItem Restore(
        Guid id, TenantId tenantId, Guid sourceEventId, int seq, string sourceKey, string currency, decimal amount, string description, DateTimeOffset occurredAt,
        SuspenseReason reason, AuditContext audit, DateTimeOffset recordedAt, SuspenseStatus status, Guid? journalId, AuditContext? resolveAudit, DateTimeOffset? resolvedAt) =>
        new(id, tenantId, sourceEventId, seq, sourceKey, currency, amount, description, occurredAt, reason, audit, recordedAt, status, journalId, resolveAudit, resolvedAt);

    public Result Resolve(Guid journalId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return FourEyesDecision.AlreadyDecided;
        }

        Status = SuspenseStatus.Resolved;
        JournalId = journalId;
        ResolveAudit = audit;
        ResolvedAt = at;
        return Result.Success();
    }
}

/// <summary>Kapatılmış muhasebe dönemi (ay). Append-only; yeniden açma yoktur.</summary>
public sealed record PeriodLock(Guid Id, TenantId TenantId, int Year, int Month, AuditContext Audit, DateTimeOffset LockedAt)
{
    public static bool IsValid(int year, int month) => year is >= 2000 and <= 2100 && month is >= 1 and <= 12;

    public bool Covers(DateOnly date) => date.Year == Year && date.Month == Month;
}
