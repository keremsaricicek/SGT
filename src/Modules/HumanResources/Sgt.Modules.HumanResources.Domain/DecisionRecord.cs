using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>
/// Dört gözlü talep kaydı tabanı: isteyen audit'i + <see cref="FourEyesDecision"/> + karar audit'i. Para/değer taşıyan ve oran/limit değiştiren
/// tüm talepler (izin, mesai, avans, kesinti, bahşiş, bordro, oran) bunu kullanır; karar yalnız Pending'den çıkışta verilir.
/// </summary>
public abstract class DecisionRecord
{
    protected DecisionRecord(Guid id, TenantId tenantId, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public DecisionStatus Status => Decision.Status;

    /// <summary>Kararın verilebilir olup olmadığı (isteyen kişi veremez; yalnız Pending); durum değişmez.</summary>
    public Result CanDecide(UserId by) => Decision.CanDecide(by);

    protected Result DecideCore(bool approve, AuditContext audit, DateTimeOffset at)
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
