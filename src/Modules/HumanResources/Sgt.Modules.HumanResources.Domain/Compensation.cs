using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Maaş avansı (Spec 039 KK2). Dört göz; taksitler bordroda kesilir (tutar bölünür, son taksit kalanı emer).</summary>
public sealed class Advance : DecisionRecord
{
    public const int MaxInstallments = 24;

    private Advance(
        Guid id, TenantId tenantId, EmployeeId employeeId, string currency, decimal amount, int installments, int firstYear, int firstMonth,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        EmployeeId = employeeId;
        Currency = currency;
        Amount = amount;
        Installments = installments;
        FirstYear = firstYear;
        FirstMonth = firstMonth;
    }

    public EmployeeId EmployeeId { get; }

    public string Currency { get; }

    public decimal Amount { get; }

    public int Installments { get; }

    public int FirstYear { get; }

    public int FirstMonth { get; }

    public static Result<Advance> Open(
        Guid id, Employee employee, EmploymentContract? contract, PayrollRates? rates, decimal amount, decimal outstanding, int installments, int firstYear, int firstMonth, DateOnly today,
        AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        if (!MoneyRules.IsValidAmount(amount) || installments is < 1 or > MaxInstallments || !PayrollPeriod.IsValid(firstYear, firstMonth)
            || firstYear * 12 + firstMonth < today.Year * 12 + today.Month)
        {
            return HrErrors.InvalidAdvance;
        }

        if (rates is null)
        {
            return HrErrors.RatesNotConfigured;
        }

        if (contract is null)
        {
            return HrErrors.NoContract;
        }

        return LimitCheck(contract, rates, amount, outstanding) is { IsFailure: true } limit
            ? limit.Error
            : new Advance(id, employee.TenantId, employee.Id, contract.Currency, amount, installments, firstYear, firstMonth, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    /// <summary>
    /// Avans tavanı: (kalan bakiye + yeni tutar) ≤ aylık brüt × azami yüzde. Kalan bakiye = personelin bekleyen + onaylı avanslarının geri alınmamış kısmı
    /// (birden çok avansla tavan aşılamaz). Talep ve onayda yeniden uygulanır.
    /// </summary>
    public static Result LimitCheck(EmploymentContract contract, PayrollRates rates, decimal amount, decimal outstanding)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(rates);
        return outstanding < 0 || outstanding + amount > MoneyRules.Round(contract.MonthlyGross * rates.MaxAdvancePercent / 100m) ? HrErrors.AdvanceLimitExceeded : Result.Success();
    }

    public static Advance Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, string currency, decimal amount, int installments, int firstYear, int firstMonth,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, employeeId, currency, amount, installments, firstYear, firstMonth, requestAudit, requestedAt, decision, decisionAudit);

    /// <summary>k. taksit (1 tabanlı): taban = tutar/n aşağı yuvarlanır; son taksit kalanı alır. Toplam her zaman tutara eşittir.</summary>
    public static decimal InstallmentAmount(decimal amount, int installments, int number)
    {
        if (installments < 1 || number < 1 || number > installments)
        {
            throw new ArgumentOutOfRangeException(nameof(number));
        }

        var baseAmount = decimal.Floor(amount / installments * 100m) / 100m;
        return number == installments ? amount - (baseAmount * (installments - 1)) : baseAmount;
    }

    public bool IsSameAs(EmployeeId employeeId, decimal amount, int installments, int firstYear, int firstMonth) =>
        EmployeeId == employeeId && Amount == amount && Installments == installments && FirstYear == firstYear && FirstMonth == firstMonth;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}

/// <summary>Tek seferlik kesinti (Spec 039 KK3). Dört göz; onaylı ve bordroya bağlanmamış kesinti, dönemi (ve sonrası) bordroda kesilir.</summary>
public sealed class Deduction : DecisionRecord
{
    private Deduction(
        Guid id, TenantId tenantId, EmployeeId employeeId, string currency, decimal amount, int year, int month, string label,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        EmployeeId = employeeId;
        Currency = currency;
        Amount = amount;
        Year = year;
        Month = month;
        Label = label;
    }

    public EmployeeId EmployeeId { get; }

    public string Currency { get; }

    public decimal Amount { get; }

    public int Year { get; }

    public int Month { get; }

    /// <summary>Kısa etiket (ör. "Ekipman bedeli"). Kişisel/sağlık verisi yazılmaz.</summary>
    public string Label { get; }

    public static Result<Deduction> Open(
        Guid id, Employee employee, string? currency, decimal amount, int year, int month, string? label, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var cur = currency?.Trim().ToUpperInvariant();
        var text = label?.Trim() ?? string.Empty;
        if (!SupportedCurrencies.IsSupported(cur) || !MoneyRules.IsValidAmount(amount) || !PayrollPeriod.IsValid(year, month) || text.Length is 0 or > 100)
        {
            return HrErrors.InvalidDeduction;
        }

        return new Deduction(id, employee.TenantId, employee.Id, cur!, amount, year, month, text, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static Deduction Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, string currency, decimal amount, int year, int month, string label,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, employeeId, currency, amount, year, month, label, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameAs(EmployeeId employeeId, string currency, decimal amount, int year, int month, string label) =>
        EmployeeId == employeeId && string.Equals(Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase) && Amount == amount && Year == year && Month == month && Label == label.Trim();

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}

public static class PayrollPeriod
{
    public static bool IsValid(int year, int month) => year is >= 2000 and <= 2100 && month is >= 1 and <= 12;

    public static DateOnly Last(int year, int month) => new(year, month, DateTime.DaysInMonth(year, month));
}

/// <summary>Bahşiş payı: katılımcı, ağırlık ve hesaplanıp SAKLANAN tutar.</summary>
public sealed record TroncShare(EmployeeId EmployeeId, decimal Weight, decimal Amount);

/// <summary>
/// Bahşiş (tronc) havuzu (Spec 039 KK4). Paylar oluşturulurken en büyük kalan yöntemiyle kuruşa dağıtılır; toplam tam eşittir.
/// Saklanan paylar dönülür (yeniden hesaplama yok). Dört göz.
/// </summary>
public sealed class TroncPool : DecisionRecord
{
    public const int MaxParticipants = 200;

    private TroncPool(
        Guid id, TenantId tenantId, DateOnly businessDate, string currency, decimal total, IReadOnlyList<TroncShare> shares,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        BusinessDate = businessDate;
        Currency = currency;
        Total = total;
        Shares = shares;
    }

    public DateOnly BusinessDate { get; }

    public string Currency { get; }

    public decimal Total { get; }

    public IReadOnlyList<TroncShare> Shares { get; }

    public static Result<TroncPool> Open(
        Guid id, TenantId tenantId, DateOnly businessDate, string? currency, decimal total, IReadOnlyList<(EmployeeId Employee, decimal Weight)> participants, DateOnly today,
        AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(participants);
        ArgumentNullException.ThrowIfNull(audit);
        var cur = currency?.Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(cur) || !MoneyRules.IsValidAmount(total) || businessDate > today || businessDate.Year < 2000
            || participants.Count is 0 or > MaxParticipants || participants.Select(p => p.Employee).Distinct().Count() != participants.Count
            || participants.Any(p => p.Weight <= 0 || p.Weight > 1_000_000m || decimal.Round(p.Weight, 2) != p.Weight))
        {
            return HrErrors.InvalidTronc;
        }

        return new TroncPool(id, tenantId, businessDate, cur!, total, Distribute(total, participants), audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    /// <summary>
    /// En büyük kalan yöntemi: pay = toplam × ağırlık / ağırlıklar toplamı; kuruşa aşağı yuvarlanır, kalan kuruşlar en büyük kesirli kalandan başlayarak
    /// (eşitlikte personel kimliği sırasıyla) birer kuruş dağıtılır. Sonuç deterministiktir ve toplamı tam tutara eşittir.
    /// </summary>
    public static IReadOnlyList<TroncShare> Distribute(decimal total, IReadOnlyList<(EmployeeId Employee, decimal Weight)> participants)
    {
        ArgumentNullException.ThrowIfNull(participants);
        var weightSum = participants.Sum(p => p.Weight);
        var cents = (long)(total * 100m);
        var rows = participants.Select(p =>
        {
            var exact = cents * p.Weight / weightSum;
            var floor = decimal.Floor(exact);
            return (p.Employee, p.Weight, Floor: (long)floor, Remainder: exact - floor);
        }).ToList();
        var leftover = cents - rows.Sum(r => r.Floor);
        var winners = rows.OrderByDescending(r => r.Remainder).ThenBy(r => r.Employee.Value).Take((int)leftover).Select(r => r.Employee).ToHashSet();
        return rows.Select(r => new TroncShare(r.Employee, r.Weight, (r.Floor + (winners.Contains(r.Employee) ? 1 : 0)) / 100m)).ToList();
    }

    public static TroncPool Restore(
        Guid id, TenantId tenantId, DateOnly businessDate, string currency, decimal total, IReadOnlyList<TroncShare> shares,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, businessDate, currency, total, shares, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameAs(DateOnly businessDate, string currency, decimal total, IReadOnlyList<(EmployeeId Employee, decimal Weight)> participants) =>
        BusinessDate == businessDate && string.Equals(Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase) && Total == total && participants.Count == Shares.Count
        && participants.All(p => Shares.Any(s => s.EmployeeId == p.Employee && s.Weight == p.Weight));

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}
