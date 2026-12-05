using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

/// <summary>Spec 039 (PARA KODU): bordro hesabı, bahşiş dağıtımı, avans taksitleri, oran doğrulama ve dört göz.</summary>
public sealed class PayrollTests
{
    private static PayrollRates Rates(decimal tax = 15m, decimal ss = 10m, decimal er = 12m, decimal mult = 1.5m, decimal divisor = 200m, bool troncTaxable = false, decimal maxAdvance = 50m) =>
        PayrollRates.Propose(Guid.NewGuid(), T.Tenant, mult, tax, ss, er, divisor, troncTaxable, maxAdvance, T.Audit(), T.Now).Value;

    private static readonly EmployeeId E1 = new(Guid.Parse("00000000-0000-0000-0000-000000000001"));
    private static readonly EmployeeId E2 = new(Guid.Parse("00000000-0000-0000-0000-000000000002"));
    private static readonly EmployeeId E3 = new(Guid.Parse("00000000-0000-0000-0000-000000000003"));

    private static PayrollInputs Inputs(PayrollRates rates, params PayrollEmployeeInput[] employees) =>
        new(rates, employees, [], [], [], []);

    [Fact]
    public void Net_pay_follows_the_configured_rates_exactly()
    {
        var inputs = Inputs(Rates(), new PayrollEmployeeInput(E1, "E000001", "TRY", 60_000m)) with
        {
            Overtime = [new PendingOvertime(Guid.NewGuid(), E1, 120)],
        };
        var line = Assert.Single(PayrollCalculator.Calculate(inputs).Value.Lines);

        // 60.000 × 120 × 1,5 / (200 × 60) = 900,00
        Assert.Equal(900m, line.OvertimePay);
        Assert.Equal(9_135m, line.IncomeTax);       // (60.000 + 900) × %15
        Assert.Equal(6_090m, line.EmployeeSocial);  // %10
        Assert.Equal(7_308m, line.EmployerSocial);  // %12 (işveren maliyeti, net'e girmez)
        Assert.Equal(60_000m + 900m - 9_135m - 6_090m, line.Net);
    }

    [Fact]
    public void Rounding_is_banker_style_to_two_decimals()
    {
        // 100,05 × %10 = 10,005 -> 10,00 (ToEven); 100,15 × %10 = 10,015 -> 10,02
        var a = PayrollCalculator.Calculate(Inputs(Rates(tax: 0, ss: 10m), new PayrollEmployeeInput(E1, "E1", "TRY", 100.05m))).Value.Lines[0];
        var b = PayrollCalculator.Calculate(Inputs(Rates(tax: 0, ss: 10m), new PayrollEmployeeInput(E1, "E1", "TRY", 100.15m))).Value.Lines[0];
        Assert.Equal(10.00m, a.EmployeeSocial);
        Assert.Equal(10.02m, b.EmployeeSocial);
    }

    [Fact]
    public void Tronc_is_taxed_only_when_rates_say_so_and_never_for_social_security()
    {
        var tronc = new PendingTronc(Guid.NewGuid(), "TRY", [(E1, "E1", 1_000m)]);
        var employee = new PayrollEmployeeInput(E1, "E1", "TRY", 10_000m);
        var plain = PayrollCalculator.Calculate(Inputs(Rates(tax: 10m, ss: 10m)  , employee) with { Tronc = [tronc] }).Value.Lines[0];
        var taxed = PayrollCalculator.Calculate(Inputs(Rates(tax: 10m, ss: 10m, troncTaxable: true), employee) with { Tronc = [tronc] }).Value.Lines[0];

        Assert.Equal(1_000m, plain.IncomeTax);
        Assert.Equal(1_100m, taxed.IncomeTax);
        Assert.Equal(1_000m, plain.EmployeeSocial);
        Assert.Equal(1_000m, taxed.EmployeeSocial);
        Assert.Equal(10_000m + 1_000m - 1_000m - 1_000m, plain.Net);
    }

    [Fact]
    public void Lines_are_per_employee_and_currency_and_advances_deductions_reduce_net()
    {
        var advance = new PendingAdvance(Guid.NewGuid(), E1, "E1", "TRY", 10_000m, 3, 0);
        var deduction = new PendingDeduction(Guid.NewGuid(), E1, "E1", "TRY", 250m);
        var euroTronc = new PendingTronc(Guid.NewGuid(), "EUR", [(E1, "E1", 40m)]);
        var draft = PayrollCalculator.Calculate(
            Inputs(Rates(tax: 0, ss: 0), new PayrollEmployeeInput(E1, "E1", "TRY", 50_000m)) with { Advances = [advance], Deductions = [deduction], Tronc = [euroTronc] }).Value;

        Assert.Equal(2, draft.Lines.Count);
        var try_ = draft.Lines.Single(l => l.Currency == "TRY");
        Assert.Equal(3_333.33m, try_.AdvanceDeduction);
        Assert.Equal(50_000m - 3_333.33m - 250m, try_.Net);
        Assert.Equal(40m, draft.Lines.Single(l => l.Currency == "EUR").Net);
        var recovery = Assert.Single(draft.Links.Advances);
        Assert.Equal((1, 3_333.33m), (recovery.InstallmentNo, recovery.Amount));
        Assert.Single(draft.Links.Deductions);
        Assert.Single(draft.Links.TroncPools);
    }

    [Fact]
    public void Negative_net_defers_that_lines_deductions_and_advances_instead_of_refusing_the_whole_run()
    {
        var huge = new PendingDeduction(Guid.NewGuid(), E1, "E000007", "TRY", 99_999m);
        var advance = new PendingAdvance(Guid.NewGuid(), E1, "E000007", "TRY", 6_000m, 3, 0);
        var inputs = Inputs(Rates(tax: 0, ss: 0), new PayrollEmployeeInput(E1, "E000007", "TRY", 1_000m), new PayrollEmployeeInput(E2, "E000008", "TRY", 2_000m)) with
        {
            Deductions = [huge],
            Advances = [advance],
        };

        var draft = PayrollCalculator.Calculate(inputs).Value;

        Assert.Equal(2, draft.Lines.Count);
        var line = draft.Lines.Single(l => l.EmployeeNumber == "E000007");
        Assert.Equal((1_000m, 0m, 0m, 1_000m), (line.Gross, line.AdvanceDeduction, line.OtherDeduction, line.Net));
        Assert.Empty(draft.Links.Deductions);
        Assert.Empty(draft.Links.Advances);
        Assert.Equal(
            [(PayrollDeferral.AdvanceKind, 1), (PayrollDeferral.DeductionKind, 0)],
            draft.Deferrals.OrderBy(d => d.Kind).Select(d => (d.Kind, d.InstallmentNo)).ToList());
        Assert.All(draft.Deferrals, d => Assert.Equal(PayrollDeferral.NegativeNet, d.Reason));
    }

    [Fact]
    public void Net_stays_negative_only_when_the_rates_themselves_exceed_gross_and_empty_run_is_refused()
    {
        var negative = PayrollCalculator.Calculate(Inputs(Rates(tax: 60, ss: 60), new PayrollEmployeeInput(E1, "E000007", "TRY", 1_000m)));
        Assert.Equal("Hr.NegativeNet", negative.Error.Code);
        Assert.Contains("E000007", negative.Error.Message, StringComparison.Ordinal);
        Assert.Equal(HrErrors.PayrollEmpty, PayrollCalculator.Calculate(Inputs(Rates())).Error);
    }

    [Fact]
    public void Advance_and_deduction_of_staff_without_a_contract_in_that_currency_do_not_open_a_zero_gross_line()
    {
        var left = new PayrollEmployeeInput(E1, "E1", "TRY", 10_000m);
        var inputs = Inputs(Rates(tax: 0, ss: 0), left) with
        {
            Deductions = [new PendingDeduction(Guid.NewGuid(), E2, "E2", "TRY", 100m), new PendingDeduction(Guid.NewGuid(), E1, "E1", "EUR", 50m)],
            Advances = [new PendingAdvance(Guid.NewGuid(), E2, "E2", "TRY", 5_000m, 5, 1)],
        };

        var draft = PayrollCalculator.Calculate(inputs).Value;

        var only = Assert.Single(draft.Lines);
        Assert.Equal("E1", only.EmployeeNumber);
        Assert.Empty(draft.Links.Deductions);
        Assert.Empty(draft.Links.Advances);
        Assert.Equal(3, draft.Deferrals.Count);
        Assert.All(draft.Deferrals, d => Assert.Equal(PayrollDeferral.NoContract, d.Reason));
        Assert.Equal(2, draft.Deferrals.Single(d => d.Kind == PayrollDeferral.AdvanceKind).InstallmentNo);
    }

    [Fact]
    public void Advance_balance_of_staff_leaving_this_month_is_collected_from_the_final_pay_in_one_go()
    {
        var advance = new PendingAdvance(Guid.NewGuid(), E1, "E1", "TRY", 3_000m, 3, 1, Settle: true);
        var draft = PayrollCalculator.Calculate(Inputs(Rates(tax: 0, ss: 0), new PayrollEmployeeInput(E1, "E1", "TRY", 10_000m)) with { Advances = [advance] }).Value;

        Assert.Equal([2, 3], draft.Links.Advances.Select(a => a.InstallmentNo).ToList());
        Assert.Equal(2_000m, draft.Lines[0].AdvanceDeduction); // 3.000 avansın 2. ve 3. taksiti (1.000 + 1.000)
        Assert.Equal(8_000m, draft.Lines[0].Net);
    }

    [Fact]
    public void Settlement_that_would_make_net_negative_defers_the_advance_instead_of_failing()
    {
        var advance = new PendingAdvance(Guid.NewGuid(), E1, "E1", "TRY", 90_000m, 3, 0, Settle: true);
        var draft = PayrollCalculator.Calculate(Inputs(Rates(tax: 0, ss: 0), new PayrollEmployeeInput(E1, "E1", "TRY", 10_000m)) with { Advances = [advance] }).Value;

        Assert.Equal(10_000m, draft.Lines[0].Net);
        Assert.Empty(draft.Links.Advances);
        Assert.Equal(PayrollDeferral.NegativeNet, Assert.Single(draft.Deferrals).Reason);
    }

    [Fact]
    public void Overtime_without_contract_is_left_for_a_later_run()
    {
        var inputs = Inputs(Rates(), new PayrollEmployeeInput(E1, "E1", "TRY", 1_000m)) with { Overtime = [new PendingOvertime(Guid.NewGuid(), E2, 60)] };
        Assert.Empty(PayrollCalculator.Calculate(inputs).Value.Links.Overtime);
    }

    [Theory]
    [InlineData(1000, 3)]
    [InlineData(100.01, 7)]
    [InlineData(0.05, 3)]
    [InlineData(99999.99, 24)]
    public void Advance_installments_always_sum_to_the_amount(double amount, int count)
    {
        var total = (decimal)amount;
        var sum = Enumerable.Range(1, count).Sum(k => Advance.InstallmentAmount(total, count, k));
        Assert.Equal(total, sum);
        Assert.All(Enumerable.Range(1, count), k => Assert.True(Advance.InstallmentAmount(total, count, k) >= 0));
    }

    [Fact]
    public void Tronc_distribution_sums_exactly_and_is_deterministic_for_random_pools()
    {
        var random = new Random(7);
        for (var round = 0; round < 300; round++)
        {
            var count = random.Next(1, 40);
            var participants = Enumerable.Range(0, count).Select(i => (new EmployeeId(Guid.NewGuid()), Weight: Math.Round((decimal)random.Next(1, 4000) / 100m, 2))).ToList();
            var total = Math.Round((decimal)random.Next(1, 10_000_000) / 100m, 2);

            var shares = TroncPool.Distribute(total, participants);
            Assert.Equal(total, shares.Sum(s => s.Amount));
            Assert.All(shares, s => Assert.True(s.Amount >= 0 && decimal.Round(s.Amount, 2) == s.Amount));
            Assert.Equal(shares, TroncPool.Distribute(total, participants));
        }
    }

    [Fact]
    public void Tronc_ties_go_to_lowest_employee_id_and_shares_follow_weights()
    {
        var shares = TroncPool.Distribute(0.01m, [(E3, 1m), (E1, 1m), (E2, 1m)]);
        Assert.Equal(0.01m, shares.Single(s => s.EmployeeId == E1).Amount);
        Assert.Equal(0m, shares.Single(s => s.EmployeeId == E2).Amount);

        var weighted = TroncPool.Distribute(100m, [(E1, 1m), (E2, 3m)]);
        Assert.Equal(25m, weighted.Single(s => s.EmployeeId == E1).Amount);
        Assert.Equal(75m, weighted.Single(s => s.EmployeeId == E2).Amount);
    }

    [Theory]
    [InlineData(0, 100, true)]
    [InlineData(5, 0, true)]
    [InlineData(0, 0, false)]
    [InlineData(100.001, 10, false)]
    public void Tronc_pool_validates_total_and_participants(double total, int participants, bool ok)
    {
        var list = Enumerable.Range(0, participants).Select(_ => (new EmployeeId(Guid.NewGuid()), 1m)).ToList();
        var result = TroncPool.Open(Guid.NewGuid(), T.Tenant, T.Today, "TRY", (decimal)total, list, T.Today, T.Audit(), T.Now);
        Assert.False(ok && result.IsSuccess);
        if (!ok)
        {
            Assert.True(result.IsFailure);
        }
    }

    [Fact]
    public void Tronc_rejects_duplicate_participants_future_dates_and_bad_currency()
    {
        Assert.True(TroncPool.Open(Guid.NewGuid(), T.Tenant, T.Today, "TRY", 10m, [(E1, 1m), (E1, 2m)], T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(TroncPool.Open(Guid.NewGuid(), T.Tenant, T.Today.AddDays(1), "TRY", 10m, [(E1, 1m)], T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(TroncPool.Open(Guid.NewGuid(), T.Tenant, T.Today, "JPY", 10m, [(E1, 1m)], T.Today, T.Audit(), T.Now).IsFailure);
        Assert.True(TroncPool.Open(Guid.NewGuid(), T.Tenant, T.Today, "TRY", 10m, [(E1, 0m)], T.Today, T.Audit(), T.Now).IsFailure);
    }

    [Theory]
    [InlineData(0.99, false)]
    [InlineData(1.0, true)]
    [InlineData(5.0, true)]
    [InlineData(5.01, false)]
    public void Rates_validate_multiplier_range(double multiplier, bool ok) =>
        Assert.Equal(ok, PayrollRates.Propose(Guid.NewGuid(), T.Tenant, (decimal)multiplier, 10, 10, 10, 200, false, 50, T.Audit(), T.Now).IsSuccess);

    [Theory]
    [InlineData(-1, 10, 10, 10, 200)]
    [InlineData(101, 10, 10, 10, 200)]
    [InlineData(10, 100.5, 10, 10, 200)]
    [InlineData(10, 10, 10, 10, 0)]
    [InlineData(10, 10, 10, 10, 745)]
    [InlineData(10, 10, 10, 101, 200)]
    public void Rates_reject_out_of_range_values(double tax, double ss, double er, double maxAdvance, double divisor) =>
        Assert.Equal(HrErrors.InvalidRates, PayrollRates.Propose(Guid.NewGuid(), T.Tenant, 1.5m, (decimal)tax, (decimal)ss, (decimal)er, (decimal)divisor, false, (decimal)maxAdvance, T.Audit(), T.Now).Error);

    [Fact]
    public void Rates_need_a_second_person_to_approve()
    {
        var proposer = UserId.New();
        var rates = PayrollRates.Propose(Guid.NewGuid(), T.Tenant, 1.5m, 10, 10, 10, 200, false, 50, T.Audit(proposer), T.Now).Value;
        Assert.Equal(FourEyesDecision.SameUser, rates.Decide(true, T.Audit(proposer), T.Now).Error);
        Assert.True(rates.Decide(true, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, rates.Decide(true, T.Audit(), T.Now).Error);
    }

    [Fact]
    public void Payroll_run_snapshots_rates_needs_second_person_and_pays_once()
    {
        var creator = UserId.New();
        var inputs = Inputs(Rates(), new PayrollEmployeeInput(E1, "E1", "TRY", 20_000m));
        var run = PayrollRun.Create(Guid.NewGuid(), T.Tenant, 2026, 11, T.Today, inputs, T.Audit(creator), T.Now).Value;

        Assert.Equal(inputs.Rates.Id, run.Rates.Id);
        Assert.Equal(HrErrors.PayrollNotApproved, run.MarkPaid(T.Audit(), T.Now).Error);
        Assert.Equal(FourEyesDecision.SameUser, run.Decide(true, T.Audit(creator), T.Now).Error);
        var approver = UserId.New();
        Assert.True(run.Decide(true, T.Audit(approver), T.Now).IsSuccess);
        Assert.Equal(HrErrors.PayerNotSeparate, run.MarkPaid(T.Audit(creator), T.Now).Error);
        Assert.Equal(HrErrors.PayerNotSeparate, run.MarkPaid(T.Audit(approver), T.Now).Error);
        Assert.True(run.MarkPaid(T.Audit(), T.Now).IsSuccess);
        Assert.Equal(HrErrors.PayrollAlreadyPaid, run.MarkPaid(T.Audit(), T.Now).Error);
        var total = Assert.Single(run.TotalsByCurrency());
        Assert.Equal(run.Lines.Sum(l => l.Net), total.Net);
    }

    [Theory]
    [InlineData(1999, 1)]
    [InlineData(2026, 13)]
    [InlineData(2027, 1)]
    public void Payroll_period_must_be_valid_and_not_in_the_future(int year, int month) =>
        Assert.Equal(HrErrors.InvalidPayrollPeriod, PayrollRun.Create(Guid.NewGuid(), T.Tenant, year, month, T.Today, Inputs(Rates(), new PayrollEmployeeInput(E1, "E1", "TRY", 1m)), T.Audit(), T.Now).Error);

    [Fact]
    public void Net_identity_holds_for_random_payrolls()
    {
        var random = new Random(11);
        for (var round = 0; round < 200; round++)
        {
            var rates = Rates(tax: random.Next(0, 40), ss: random.Next(0, 20), er: random.Next(0, 25), mult: 1 + (random.Next(0, 200) / 100m), divisor: random.Next(100, 300), troncTaxable: random.Next(2) == 0);
            var gross = Math.Round((decimal)random.Next(100_000, 20_000_000) / 100m, 2);
            var inputs = Inputs(rates, new PayrollEmployeeInput(E1, "E1", "TRY", gross)) with
            {
                Overtime = [new PendingOvertime(Guid.NewGuid(), E1, random.Next(0, 600))],
                Tronc = [new PendingTronc(Guid.NewGuid(), "TRY", [(E1, "E1", Math.Round((decimal)random.Next(0, 100_000) / 100m, 2))])],
            };
            var line = PayrollCalculator.Calculate(inputs).Value.Lines[0];
            Assert.Equal(line.Gross + line.OvertimePay + line.TroncPay - line.AdvanceDeduction - line.OtherDeduction - line.IncomeTax - line.EmployeeSocial, line.Net);
            Assert.True(line.Net >= 0);
            Assert.All(new[] { line.OvertimePay, line.IncomeTax, line.EmployeeSocial, line.EmployerSocial, line.Net }, v => Assert.Equal(decimal.Round(v, 2), v));
        }
    }

    [Fact]
    public void Advance_limit_and_prerequisites_are_enforced()
    {
        var employee = Employee.Hire(E1, T.Tenant, EmployeeNumber.FromSequence(1), T.Details().Normalize(T.Today).Value, new DateOnly(2026, 1, 1), T.Today, T.Audit(), T.Now).Value;
        var contract = EmploymentContract.Create(Guid.NewGuid(), employee, "Krupiye", "Oyun", ContractKind.Permanent, new DateOnly(2026, 1, 1), null, "TRY", 10_000m, T.Audit(), T.Now).Value;
        var rates = Rates(maxAdvance: 50m);

        Assert.True(Advance.Open(Guid.NewGuid(), employee, contract, rates, 5_000m, 0m, 5, 2026, 12, T.Today, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(HrErrors.AdvanceLimitExceeded, Advance.Open(Guid.NewGuid(), employee, contract, rates, 5_000.01m, 0m, 5, 2026, 12, T.Today, T.Audit(), T.Now).Error);
        // Birden çok avansla tavan aşılamaz: kalan bakiye yeni tutarla toplanır.
        Assert.Equal(HrErrors.AdvanceLimitExceeded, Advance.Open(Guid.NewGuid(), employee, contract, rates, 1_000m, 4_500m, 5, 2026, 12, T.Today, T.Audit(), T.Now).Error);
        Assert.True(Advance.Open(Guid.NewGuid(), employee, contract, rates, 500m, 4_500m, 5, 2026, 12, T.Today, T.Audit(), T.Now).IsSuccess);
        Assert.Equal(HrErrors.RatesNotConfigured, Advance.Open(Guid.NewGuid(), employee, contract, null, 100m, 0m, 5, 2026, 12, T.Today, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.NoContract, Advance.Open(Guid.NewGuid(), employee, null, rates, 100m, 0m, 5, 2026, 12, T.Today, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.InvalidAdvance, Advance.Open(Guid.NewGuid(), employee, contract, rates, 100m, 0m, 25, 2026, 12, T.Today, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.InvalidAdvance, Advance.Open(Guid.NewGuid(), employee, contract, rates, 100m, 0m, 2, 2026, 10, T.Today, T.Audit(), T.Now).Error);
        Assert.Equal(HrErrors.InvalidAdvance, Advance.Open(Guid.NewGuid(), employee, contract, rates, 100.005m, 0m, 2, 2026, 12, T.Today, T.Audit(), T.Now).Error);
    }
}
