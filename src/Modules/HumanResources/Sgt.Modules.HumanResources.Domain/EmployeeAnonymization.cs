using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Personel anonimleştirme talebi (Spec 054 KK2, ADR-0010): dört göz; onayda personel kaydı <see cref="Employee.Anonymize"/> ile değişir.</summary>
public sealed class EmployeeAnonymization : DecisionRecord
{
    private EmployeeAnonymization(Guid id, TenantId tenantId, EmployeeId employeeId, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit) => EmployeeId = employeeId;

    public EmployeeId EmployeeId { get; }

    public static EmployeeAnonymization Open(Guid id, TenantId tenantId, EmployeeId employeeId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return new EmployeeAnonymization(id, tenantId, employeeId, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static EmployeeAnonymization Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, employeeId, requestAudit, requestedAt, decision, decisionAudit);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}
