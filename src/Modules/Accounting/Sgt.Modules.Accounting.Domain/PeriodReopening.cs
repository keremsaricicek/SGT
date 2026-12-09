using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

/// <summary>
/// Kapalı dönemi yeniden açma talebi (dört göz, Spec 052 KK4). Dönem kilidi silinmez (append-only); onaylanan talep dönemi "etkin açık" yapar.
/// Gerekçe kodu ve kimlik bilgisi audit alanlarında taşınır.
/// </summary>
public sealed class PeriodReopening
{
    private PeriodReopening(Guid id, TenantId tenantId, int year, int month, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        Year = year;
        Month = month;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public int Year { get; }

    public int Month { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static Result<PeriodReopening> Request(Guid id, TenantId tenantId, int year, int month, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return PeriodLock.IsValid(year, month)
            ? new PeriodReopening(id, tenantId, year, month, audit, at, FourEyesDecision.Request(audit.Actor), null)
            : AccountingErrors.InvalidPeriod;
    }

    public static PeriodReopening Restore(
        Guid id, TenantId tenantId, int year, int month, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, year, month, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameRequest(int year, int month) => Year == year && Month == month;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return decided;
    }
}
