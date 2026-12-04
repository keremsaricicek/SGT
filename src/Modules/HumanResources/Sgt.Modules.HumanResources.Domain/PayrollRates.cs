using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>
/// Bordro oranları önerisi (Spec 039 KK1). Vergi/SGK kuralları sahibin kararına kadar hardcode DEĞİLDİR: oranlar dört gözlü önerilir/onaylanır.
/// Onaylı en yeni öneri yürürlüktedir; bordro koşusu kullandığı oranların kopyasını saklar.
/// </summary>
public sealed class PayrollRates : DecisionRecord
{
    private PayrollRates(
        Guid id, TenantId tenantId, decimal overtimeMultiplier, decimal incomeTaxPercent, decimal employeeSocialPercent, decimal employerSocialPercent,
        decimal monthlyHoursDivisor, bool troncTaxable, decimal maxAdvancePercent, AuditContext requestAudit, DateTimeOffset requestedAt,
        FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        OvertimeMultiplier = overtimeMultiplier;
        IncomeTaxPercent = incomeTaxPercent;
        EmployeeSocialPercent = employeeSocialPercent;
        EmployerSocialPercent = employerSocialPercent;
        MonthlyHoursDivisor = monthlyHoursDivisor;
        TroncTaxable = troncTaxable;
        MaxAdvancePercent = maxAdvancePercent;
    }

    public decimal OvertimeMultiplier { get; }

    public decimal IncomeTaxPercent { get; }

    public decimal EmployeeSocialPercent { get; }

    public decimal EmployerSocialPercent { get; }

    /// <summary>Aylık brüt / bu değer = saatlik ücret.</summary>
    public decimal MonthlyHoursDivisor { get; }

    /// <summary>Bahşiş vergi matrahına dahil mi (sahibin kararına kadar açıkça belirtilir).</summary>
    public bool TroncTaxable { get; }

    /// <summary>Avans tavanı: aylık brütün yüzdesi.</summary>
    public decimal MaxAdvancePercent { get; }

    public static Result<PayrollRates> Propose(
        Guid id, TenantId tenantId, decimal overtimeMultiplier, decimal incomeTaxPercent, decimal employeeSocialPercent, decimal employerSocialPercent,
        decimal monthlyHoursDivisor, bool troncTaxable, decimal maxAdvancePercent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var valid = overtimeMultiplier is >= 1 and <= 5 && Percent(incomeTaxPercent) && Percent(employeeSocialPercent) && Percent(employerSocialPercent)
            && Percent(maxAdvancePercent) && monthlyHoursDivisor is >= 1 and <= 744
            && decimal.Round(overtimeMultiplier, 2) == overtimeMultiplier && decimal.Round(monthlyHoursDivisor, 2) == monthlyHoursDivisor;
        return valid
            ? new PayrollRates(id, tenantId, overtimeMultiplier, incomeTaxPercent, employeeSocialPercent, employerSocialPercent, monthlyHoursDivisor, troncTaxable, maxAdvancePercent,
                audit, at, FourEyesDecision.Request(audit.Actor), null)
            : HrErrors.InvalidRates;
    }

    private static bool Percent(decimal value) => value is >= 0 and <= 100 && decimal.Round(value, 2) == value;

    public static PayrollRates Restore(
        Guid id, TenantId tenantId, decimal overtimeMultiplier, decimal incomeTaxPercent, decimal employeeSocialPercent, decimal employerSocialPercent,
        decimal monthlyHoursDivisor, bool troncTaxable, decimal maxAdvancePercent, AuditContext requestAudit, DateTimeOffset requestedAt,
        FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, overtimeMultiplier, incomeTaxPercent, employeeSocialPercent, employerSocialPercent, monthlyHoursDivisor, troncTaxable, maxAdvancePercent,
            requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameAs(PayrollRates other) =>
        other is not null && OvertimeMultiplier == other.OvertimeMultiplier && IncomeTaxPercent == other.IncomeTaxPercent && EmployeeSocialPercent == other.EmployeeSocialPercent
        && EmployerSocialPercent == other.EmployerSocialPercent && MonthlyHoursDivisor == other.MonthlyHoursDivisor && TroncTaxable == other.TroncTaxable && MaxAdvancePercent == other.MaxAdvancePercent;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}

/// <summary>Para tutarı kuralları (decimal, 2 hane, açık yuvarlama).</summary>
public static class MoneyRules
{
    public const decimal MaxAmount = 99_999_999m;

    public static bool IsValidAmount(decimal amount) => amount > 0 && amount <= MaxAmount && decimal.Round(amount, 2) == amount;

    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.ToEven);
}
