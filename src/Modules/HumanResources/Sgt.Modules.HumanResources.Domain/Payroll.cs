using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Bordro satırı: (personel, para birimi) başına. Tutarlar saklanır; net = brüt + mesai + bahşiş − avans − kesinti − vergi − SGK işçi.</summary>
public sealed record PayrollLine(
    EmployeeId EmployeeId, string EmployeeNumber, string Currency, decimal Gross, int OvertimeMinutes, decimal OvertimePay, decimal TroncPay,
    decimal AdvanceDeduction, decimal OtherDeduction, decimal IncomeTax, decimal EmployeeSocial, decimal EmployerSocial, decimal Net);

/// <summary>Bordroya bağlanan kalemler (çift ödemeyi/kesintiyi önleyen bağlantılar; DB'de UNIQUE).</summary>
public sealed record AdvanceRecovery(Guid AdvanceId, int InstallmentNo, EmployeeId EmployeeId, decimal Amount);

public sealed record PayrollLinks(
    IReadOnlyList<AdvanceRecovery> Advances, IReadOnlyList<Guid> Deductions, IReadOnlyList<Guid> TroncPools, IReadOnlyList<Guid> Overtime);

/// <summary>Bordro girdileri: okuma tarafı bunları SQL'de süzer; hesap saf domain kuralıdır.</summary>
public sealed record PayrollEmployeeInput(EmployeeId EmployeeId, string EmployeeNumber, string Currency, decimal MonthlyGross);

public sealed record PendingOvertime(Guid Id, EmployeeId EmployeeId, int Minutes);

public sealed record PendingDeduction(Guid Id, EmployeeId EmployeeId, string EmployeeNumber, string Currency, decimal Amount);

public sealed record PendingTronc(Guid PoolId, string Currency, IReadOnlyList<(EmployeeId EmployeeId, string EmployeeNumber, decimal Amount)> Shares);

public sealed record PendingAdvance(Guid AdvanceId, EmployeeId EmployeeId, string EmployeeNumber, string Currency, decimal Amount, int Installments, int RecoveredCount);

public sealed record PayrollInputs(
    PayrollRates Rates,
    IReadOnlyList<PayrollEmployeeInput> Employees,
    IReadOnlyList<PendingOvertime> Overtime,
    IReadOnlyList<PendingDeduction> Deductions,
    IReadOnlyList<PendingTronc> Tronc,
    IReadOnlyList<PendingAdvance> Advances);

public sealed record PayrollDraft(IReadOnlyList<PayrollLine> Lines, PayrollLinks Links);

/// <summary>
/// Bordro hesabı (Spec 039 KK5). Saf, decimal, açık yuvarlama (<see cref="MidpointRounding.ToEven"/>, 2 hane). Oranlar yalnız parametreden gelir.
/// Saatlik = brüt / saat böleni; mesai = brüt × dakika × çarpan / (böleni × 60) tek seferde yuvarlanır.
/// Vergi matrahı = brüt + mesai (+ bahşiş, oran önerisi izin veriyorsa); SGK matrahı = brüt + mesai.
/// </summary>
public static class PayrollCalculator
{
    public const int MaxLines = 5000;

    public static Result<PayrollDraft> Calculate(PayrollInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var rates = inputs.Rates;
        var lines = new Dictionary<(EmployeeId, string), Accumulator>();
        Accumulator Of(EmployeeId employee, string number, string currency)
        {
            if (!lines.TryGetValue((employee, currency), out var acc))
            {
                lines[(employee, currency)] = acc = new Accumulator(employee, number, currency);
            }

            return acc;
        }

        foreach (var e in inputs.Employees)
        {
            Of(e.EmployeeId, e.EmployeeNumber, e.Currency).AddGross(e.MonthlyGross);
        }

        var contractCurrency = inputs.Employees.ToDictionary(e => e.EmployeeId, e => e);
        var overtimeIds = new List<Guid>();
        foreach (var o in inputs.Overtime)
        {
            if (!contractCurrency.TryGetValue(o.EmployeeId, out var contract))
            {
                continue; // sözleşmesiz personelin mesaisi sonraki bordroya kalır (bağlanmaz)
            }

            Of(o.EmployeeId, contract.EmployeeNumber, contract.Currency).AddOvertime(o.Minutes);
            overtimeIds.Add(o.Id);
        }

        var deductionIds = new List<Guid>();
        foreach (var d in inputs.Deductions)
        {
            Of(d.EmployeeId, d.EmployeeNumber, d.Currency).AddDeduction(d.Amount);
            deductionIds.Add(d.Id);
        }

        var troncIds = new List<Guid>();
        foreach (var pool in inputs.Tronc)
        {
            foreach (var share in pool.Shares)
            {
                Of(share.EmployeeId, share.EmployeeNumber, pool.Currency).AddTronc(share.Amount);
            }

            troncIds.Add(pool.PoolId);
        }

        var recoveries = new List<AdvanceRecovery>();
        foreach (var a in inputs.Advances.Where(a => a.RecoveredCount < a.Installments))
        {
            var number = a.RecoveredCount + 1;
            var amount = Advance.InstallmentAmount(a.Amount, a.Installments, number);
            Of(a.EmployeeId, a.EmployeeNumber, a.Currency).AddAdvance(amount);
            recoveries.Add(new AdvanceRecovery(a.AdvanceId, number, a.EmployeeId, amount));
        }

        if (lines.Count == 0)
        {
            return HrErrors.PayrollEmpty;
        }

        if (lines.Count > MaxLines)
        {
            return HrErrors.PayrollTooLarge;
        }

        var result = new List<PayrollLine>(lines.Count);
        foreach (var acc in lines.Values.OrderBy(a => a.Number, StringComparer.Ordinal).ThenBy(a => a.Currency, StringComparer.Ordinal))
        {
            var line = Build(acc, rates);
            if (line.Net < 0)
            {
                return HrErrors.NegativeNet(acc.Number);
            }

            result.Add(line);
        }

        return new PayrollDraft(result, new PayrollLinks(recoveries, deductionIds, troncIds, overtimeIds));
    }

    private static PayrollLine Build(Accumulator a, PayrollRates rates)
    {
        var overtimePay = MoneyRules.Round(a.Gross * a.OvertimeMinutes * rates.OvertimeMultiplier / (rates.MonthlyHoursDivisor * 60m));
        var socialBase = a.Gross + overtimePay;
        var taxBase = socialBase + (rates.TroncTaxable ? a.TroncPay : 0m);
        var tax = MoneyRules.Round(taxBase * rates.IncomeTaxPercent / 100m);
        var employeeSocial = MoneyRules.Round(socialBase * rates.EmployeeSocialPercent / 100m);
        var employerSocial = MoneyRules.Round(socialBase * rates.EmployerSocialPercent / 100m);
        var net = a.Gross + overtimePay + a.TroncPay - a.AdvanceDeduction - a.OtherDeduction - tax - employeeSocial;
        return new PayrollLine(a.Employee, a.Number, a.Currency, a.Gross, a.OvertimeMinutes, overtimePay, a.TroncPay, a.AdvanceDeduction, a.OtherDeduction, tax, employeeSocial, employerSocial, net);
    }

    private sealed class Accumulator(EmployeeId employee, string number, string currency)
    {
        public EmployeeId Employee { get; } = employee;

        public string Number { get; } = number;

        public string Currency { get; } = currency;

        public decimal Gross { get; private set; }

        public int OvertimeMinutes { get; private set; }

        public decimal TroncPay { get; private set; }

        public decimal AdvanceDeduction { get; private set; }

        public decimal OtherDeduction { get; private set; }

        public void AddGross(decimal amount) => Gross += amount;

        public void AddOvertime(int minutes) => OvertimeMinutes += minutes;

        public void AddTronc(decimal amount) => TroncPay += amount;

        public void AddAdvance(decimal amount) => AdvanceDeduction += amount;

        public void AddDeduction(decimal amount) => OtherDeduction += amount;
    }
}

/// <summary>
/// Bordro koşusu (Spec 039 KK5-KK6). Oluşturan = isteyen; ikinci kişi onaylar (dört göz). Onaylı koşu ödenebilir (bir kez).
/// Satırlar, kullanılan oranların kopyası ve bağlantılar oluşturma anında sabitlenir; onaydan sonra hiçbiri değişmez.
/// </summary>
public sealed class PayrollRun : DecisionRecord
{
    private PayrollRun(
        Guid id, TenantId tenantId, int year, int month, PayrollRates rates, IReadOnlyList<PayrollLine> lines, PayrollLinks links,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, DateTimeOffset? paidAt, AuditContext? paidAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        Year = year;
        Month = month;
        Rates = rates;
        Lines = lines;
        Links = links;
        PaidAt = paidAt;
        PaidAudit = paidAudit;
    }

    public int Year { get; }

    public int Month { get; }

    /// <summary>Koşunun kullandığı oranlar (kimliği önerinin kimliğidir).</summary>
    public PayrollRates Rates { get; }

    public IReadOnlyList<PayrollLine> Lines { get; }

    public PayrollLinks Links { get; }

    public DateTimeOffset? PaidAt { get; private set; }

    public AuditContext? PaidAudit { get; private set; }

    public bool IsPaid => PaidAt is not null;

    public static Result<PayrollRun> Create(
        Guid id, TenantId tenantId, int year, int month, DateOnly today, PayrollInputs inputs, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(audit);
        if (!PayrollPeriod.IsValid(year, month) || year * 12 + month > today.Year * 12 + today.Month)
        {
            return HrErrors.InvalidPayrollPeriod;
        }

        var draft = PayrollCalculator.Calculate(inputs);
        return draft.IsFailure
            ? draft.Error
            : new PayrollRun(id, tenantId, year, month, inputs.Rates, draft.Value.Lines, draft.Value.Links, audit, at, FourEyesDecision.Request(audit.Actor), null, null, null);
    }

    public static PayrollRun Restore(
        Guid id, TenantId tenantId, int year, int month, PayrollRates rates, IReadOnlyList<PayrollLine> lines, PayrollLinks links,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, DateTimeOffset? paidAt, AuditContext? paidAudit) =>
        new(id, tenantId, year, month, rates, lines, links, requestAudit, requestedAt, decision, decisionAudit, paidAt, paidAudit);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);

    /// <summary>Onaylı ve ödenmemiş koşuyu ödenmiş yapar (tek seferlik).</summary>
    public Result MarkPaid(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (IsPaid)
        {
            return HrErrors.PayrollAlreadyPaid;
        }

        if (Status != DecisionStatus.Approved)
        {
            return HrErrors.PayrollNotApproved;
        }

        // Görev ayrımı: ödeyen, bordroyu oluşturan ve onaylayandan farklı olmalı (oluştur + onayla + öde tek kişide toplanamaz).
        if (audit.Actor == RequestAudit.Actor || audit.Actor == Decision.DecidedBy)
        {
            return HrErrors.PayerNotSeparate;
        }

        PaidAt = at;
        PaidAudit = audit;
        return Result.Success();
    }

    public IReadOnlyList<(string Currency, decimal Gross, decimal OvertimePay, decimal TroncPay, decimal AdvanceDeduction, decimal OtherDeduction, decimal IncomeTax, decimal EmployeeSocial, decimal EmployerSocial, decimal Net, int Count)> TotalsByCurrency() =>
        Lines.GroupBy(l => l.Currency).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, g.Sum(l => l.Gross), g.Sum(l => l.OvertimePay), g.Sum(l => l.TroncPay), g.Sum(l => l.AdvanceDeduction), g.Sum(l => l.OtherDeduction),
                g.Sum(l => l.IncomeTax), g.Sum(l => l.EmployeeSocial), g.Sum(l => l.EmployerSocial), g.Sum(l => l.Net), g.Count())).ToList();
}
