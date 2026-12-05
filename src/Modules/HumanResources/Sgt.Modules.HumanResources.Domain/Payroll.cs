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

/// <summary>Settle: personelin işten çıkış ayı bu dönemdir; kalan taksitlerin hepsi SON maaştan tek seferde tahsil edilir (net sıfırın altına düşerse ertelenir).</summary>
public sealed record PendingAdvance(Guid AdvanceId, EmployeeId EmployeeId, string EmployeeNumber, string Currency, decimal Amount, int Installments, int RecoveredCount, bool Settle = false);

/// <summary>
/// Bordroya girmeyen (ertelenen) onaylı kalem: kalem bağlanmaz, bir sonraki koşuya (veya iptal yoluna) kalır. Kind: Advance | Deduction.
/// Reason: NoContract (personelin bu dönemde bu para biriminde geçerli sözleşmesi/çalışması yok) | NegativeNet (satır net'i sıfırın altına düşerdi).
/// InstallmentNo yalnız avansta (ertelenen ilk taksit), kesintide 0.
/// </summary>
public sealed record PayrollDeferral(string Kind, Guid ItemId, int InstallmentNo, EmployeeId EmployeeId, string EmployeeNumber, string Currency, decimal Amount, string Reason)
{
    public const string AdvanceKind = "Advance";
    public const string DeductionKind = "Deduction";
    public const string NoContract = "NoContract";
    public const string NegativeNet = "NegativeNet";
}

public sealed record PayrollInputs(
    PayrollRates Rates,
    IReadOnlyList<PayrollEmployeeInput> Employees,
    IReadOnlyList<PendingOvertime> Overtime,
    IReadOnlyList<PendingDeduction> Deductions,
    IReadOnlyList<PendingTronc> Tronc,
    IReadOnlyList<PendingAdvance> Advances);

public sealed record PayrollDraft(IReadOnlyList<PayrollLine> Lines, PayrollLinks Links, IReadOnlyList<PayrollDeferral> Deferrals);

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

        // Sözleşmesi/çalışması bu dönemde ve bu para biriminde geçerli olmayan personelin avans/kesintisi brüt=0 satır AÇMAZ: ertelenir.
        // (Bahşiş ve mesai kazanılmış haktır; kendi kuralıyla satıra girer.)
        var eligible = inputs.Employees.Select(e => (e.EmployeeId, e.Currency)).ToHashSet();
        var deferrals = new List<PayrollDeferral>();
        foreach (var d in inputs.Deductions)
        {
            if (!eligible.Contains((d.EmployeeId, d.Currency)))
            {
                deferrals.Add(new PayrollDeferral(PayrollDeferral.DeductionKind, d.Id, 0, d.EmployeeId, d.EmployeeNumber, d.Currency, d.Amount, PayrollDeferral.NoContract));
                continue;
            }

            Of(d.EmployeeId, d.EmployeeNumber, d.Currency).AddDeduction(d);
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

        foreach (var a in inputs.Advances.Where(a => a.RecoveredCount < a.Installments))
        {
            var first = a.RecoveredCount + 1;
            if (!eligible.Contains((a.EmployeeId, a.Currency)))
            {
                deferrals.Add(new PayrollDeferral(PayrollDeferral.AdvanceKind, a.AdvanceId, first, a.EmployeeId, a.EmployeeNumber, a.Currency, Advance.InstallmentAmount(a.Amount, a.Installments, first), PayrollDeferral.NoContract));
                continue;
            }

            var acc = Of(a.EmployeeId, a.EmployeeNumber, a.Currency);
            var last = a.Settle ? a.Installments : first; // son maaşta kalan bakiyenin tamamı tahsil edilir
            for (var number = first; number <= last; number++)
            {
                acc.AddRecovery(new AdvanceRecovery(a.AdvanceId, number, a.EmployeeId, Advance.InstallmentAmount(a.Amount, a.Installments, number)));
            }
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
            if (line.Net < 0 && acc.HasDeferrable)
            {
                // Tek satırın negatif neti tüm koşuyu kilitlemez: o satırın avans/kesintisi ertelenir, satır onlarsız yeniden kurulur.
                deferrals.AddRange(acc.DeferAll());
                line = Build(acc, rates);
            }

            if (line.Net < 0)
            {
                return HrErrors.NegativeNet(acc.Number);
            }

            result.Add(line);
        }

        var deductionIds = lines.Values.SelectMany(a => a.DeductionIds).ToList();
        var recoveries = lines.Values.SelectMany(a => a.Recoveries).OrderBy(r => r.AdvanceId).ThenBy(r => r.InstallmentNo).ToList();
        return new PayrollDraft(result, new PayrollLinks(recoveries, deductionIds, troncIds, overtimeIds), deferrals);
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
        private readonly List<PendingDeduction> _deductions = [];
        private readonly List<AdvanceRecovery> _recoveries = [];

        public EmployeeId Employee { get; } = employee;

        public string Number { get; } = number;

        public string Currency { get; } = currency;

        public decimal Gross { get; private set; }

        public int OvertimeMinutes { get; private set; }

        public decimal TroncPay { get; private set; }

        public decimal AdvanceDeduction => _recoveries.Sum(r => r.Amount);

        public decimal OtherDeduction => _deductions.Sum(d => d.Amount);

        public bool HasDeferrable => _deductions.Count > 0 || _recoveries.Count > 0;

        public IEnumerable<Guid> DeductionIds => _deductions.Select(d => d.Id);

        public IReadOnlyList<AdvanceRecovery> Recoveries => _recoveries;

        public void AddGross(decimal amount) => Gross += amount;

        public void AddOvertime(int minutes) => OvertimeMinutes += minutes;

        public void AddTronc(decimal amount) => TroncPay += amount;

        public void AddRecovery(AdvanceRecovery recovery) => _recoveries.Add(recovery);

        public void AddDeduction(PendingDeduction deduction) => _deductions.Add(deduction);

        /// <summary>Satırın avans/kesintisini bağlantısız bırakır ve ertelenenleri döner (avansta her avansın ilk ertelenen taksiti).</summary>
        public List<PayrollDeferral> DeferAll()
        {
            var deferred = _deductions.Select(d => new PayrollDeferral(PayrollDeferral.DeductionKind, d.Id, 0, d.EmployeeId, d.EmployeeNumber, d.Currency, d.Amount, PayrollDeferral.NegativeNet))
                .Concat(_recoveries.GroupBy(r => r.AdvanceId).Select(g =>
                {
                    var first = g.OrderBy(r => r.InstallmentNo).First();
                    return new PayrollDeferral(PayrollDeferral.AdvanceKind, g.Key, first.InstallmentNo, Employee, Number, Currency, g.Sum(r => r.Amount), PayrollDeferral.NegativeNet);
                })).ToList();
            _deductions.Clear();
            _recoveries.Clear();
            return deferred;
        }
    }
}

/// <summary>
/// Bordro koşusu (Spec 039 KK5-KK6). Oluşturan = isteyen; ikinci kişi onaylar (dört göz). Onaylı koşu ödenebilir (bir kez).
/// Satırlar, kullanılan oranların kopyası ve bağlantılar oluşturma anında sabitlenir; onaydan sonra hiçbiri değişmez.
/// </summary>
public sealed class PayrollRun : DecisionRecord
{
    private PayrollRun(
        Guid id, TenantId tenantId, int year, int month, PayrollRates rates, IReadOnlyList<PayrollLine> lines, PayrollLinks links, IReadOnlyList<PayrollDeferral> deferrals,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, DateTimeOffset? paidAt, AuditContext? paidAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        Year = year;
        Month = month;
        Rates = rates;
        Lines = lines;
        Links = links;
        Deferrals = deferrals;
        PaidAt = paidAt;
        PaidAudit = paidAudit;
    }

    public int Year { get; }

    public int Month { get; }

    /// <summary>Koşunun kullandığı oranlar (kimliği önerinin kimliğidir).</summary>
    public PayrollRates Rates { get; }

    public IReadOnlyList<PayrollLine> Lines { get; }

    public PayrollLinks Links { get; }

    /// <summary>Bu koşuya girmeyen (ertelenen) onaylı avans/kesinti kalemleri; oluşturma anında sabitlenir.</summary>
    public IReadOnlyList<PayrollDeferral> Deferrals { get; }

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
            : new PayrollRun(id, tenantId, year, month, inputs.Rates, draft.Value.Lines, draft.Value.Links, draft.Value.Deferrals, audit, at, FourEyesDecision.Request(audit.Actor), null, null, null);
    }

    public static PayrollRun Restore(
        Guid id, TenantId tenantId, int year, int month, PayrollRates rates, IReadOnlyList<PayrollLine> lines, PayrollLinks links, IReadOnlyList<PayrollDeferral> deferrals,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, DateTimeOffset? paidAt, AuditContext? paidAudit) =>
        new(id, tenantId, year, month, rates, lines, links, deferrals, requestAudit, requestedAt, decision, decisionAudit, paidAt, paidAudit);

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
