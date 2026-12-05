using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

public enum PayrollItemKind
{
    Advance,
    Deduction,
}

/// <summary>
/// Onaylı avans/kesintiyi bordro dışında bırakan dört gözlü iptal talebi (denetim F2). Onaylı kalem silinmez/güncellenmez (değer kaydı);
/// iptal ayrı bir kayıttır. Remaining: iptal anındaki geri alınmamış tutar (avansta tutar − tahsil edilen taksitler, kesintide tutar); bordro dışı
/// ayrı alacak/silme kararı bu tutar üzerindendir. Onaydan sonra kalem bordro girdisine girmez.
/// </summary>
public sealed class PayrollItemCancellation : DecisionRecord
{
    private PayrollItemCancellation(
        Guid id, TenantId tenantId, PayrollItemKind kind, Guid itemId, EmployeeId employeeId, string currency, decimal remaining,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        Kind = kind;
        ItemId = itemId;
        EmployeeId = employeeId;
        Currency = currency;
        Remaining = remaining;
    }

    public PayrollItemKind Kind { get; }

    public Guid ItemId { get; }

    public EmployeeId EmployeeId { get; }

    public string Currency { get; }

    public decimal Remaining { get; }

    public static Result<PayrollItemCancellation> Open(
        Guid id, TenantId tenantId, PayrollItemKind kind, Guid itemId, EmployeeId employeeId, string currency, decimal remaining, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!Enum.IsDefined(kind))
        {
            return HrErrors.InvalidCancellation;
        }

        return !MoneyRules.IsValidAmount(remaining) || !SupportedCurrencies.IsSupported(currency)
            ? HrErrors.ItemNotCancellable
            : new PayrollItemCancellation(id, tenantId, kind, itemId, employeeId, currency, remaining, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static PayrollItemCancellation Restore(
        Guid id, TenantId tenantId, PayrollItemKind kind, Guid itemId, EmployeeId employeeId, string currency, decimal remaining,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, kind, itemId, employeeId, currency, remaining, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameAs(PayrollItemKind kind, Guid itemId) => Kind == kind && ItemId == itemId;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}
