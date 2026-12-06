using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum DropSessionStatus
{
    Open,
    Closed,
}

public enum DropSessionChangeKind
{
    Opened,
    Closed,
}

/// <summary>Denetime düşecek sayım oturumu olayı.</summary>
public sealed record DropSessionChange(Guid Id, DropSessionChangeKind Kind, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>
/// Drop sayım oturumu (Spec 056): sayım ekibinin bir iş gününde drop kutularını saydığı çatı. Kimliği istemcinin idempotency anahtarıdır.
/// Oturumda masa başına sayım girişi (TableDrop işlemi) yapılır; onay bekleyen giriş varken oturum kapanmaz, kapalı oturuma giriş yapılmaz.
/// </summary>
public sealed class DropCountSession
{
    private readonly List<DropSessionChange> _pending = [];

    private DropCountSession(
        Guid id, TenantId tenantId, DateOnly businessDate, DropSessionStatus status, AuditContext openAudit, DateTimeOffset openedAt, AuditContext? closeAudit, DateTimeOffset? closedAt)
    {
        Id = id;
        TenantId = tenantId;
        BusinessDate = businessDate;
        Status = status;
        OpenAudit = openAudit;
        OpenedAt = openedAt;
        CloseAudit = closeAudit;
        ClosedAt = closedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public DateOnly BusinessDate { get; }

    public DropSessionStatus Status { get; private set; }

    public AuditContext OpenAudit { get; }

    public DateTimeOffset OpenedAt { get; }

    public AuditContext? CloseAudit { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public bool IsOpen => Status == DropSessionStatus.Open;

    public IReadOnlyList<DropSessionChange> PendingChanges => _pending;

    public static DropCountSession Open(Guid id, TenantId tenantId, DateOnly businessDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var session = new DropCountSession(id, tenantId, businessDate, DropSessionStatus.Open, audit, at, null, null);
        session._pending.Add(new DropSessionChange(Guid.NewGuid(), DropSessionChangeKind.Opened, audit, at));
        return session;
    }

    public static DropCountSession Restore(
        Guid id, TenantId tenantId, DateOnly businessDate, DropSessionStatus status, AuditContext openAudit, DateTimeOffset openedAt, AuditContext? closeAudit, DateTimeOffset? closedAt) =>
        new(id, tenantId, businessDate, status, openAudit, openedAt, closeAudit, closedAt);

    /// <summary>Açılışı yapan aynı istek (idempotency): iş günü aynıdır.</summary>
    public bool IsSameOpen(DateOnly businessDate) => BusinessDate == businessDate;

    public Result Close(int pendingEntries, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return FinanceErrors.DropSessionClosed;
        }

        if (pendingEntries > 0)
        {
            return FinanceErrors.DropEntriesPending;
        }

        Status = DropSessionStatus.Closed;
        CloseAudit = audit;
        ClosedAt = at;
        _pending.Add(new DropSessionChange(Guid.NewGuid(), DropSessionChangeKind.Closed, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
