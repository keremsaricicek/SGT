using System.Net;
using System.Net.Http.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application;
using Sgt.Modules.HumanResources.Application.Payroll;

namespace Sgt.Api.Tests;

internal static class HrPay
{
    public static readonly string[] Maker =
    [
        .. HrApi.Staff, "hr.payroll_rates:propose", "hr.payroll:create", "hr.advances:request", "hr.deductions:request", "hr.tronc:create", "hr.overtime:request",
    ];

    public static readonly string[] Payer = ["hr.payroll:pay"];

    public static readonly string[] Checker = ["hr.payroll_rates:approve", "hr.payroll:approve", "hr.advances:approve", "hr.deductions:approve", "hr.tronc:approve", "hr.overtime:approve"];

    public const string OldHire = "2015-01-01";

    public static object Rates(Guid? id = null, decimal tax = 15m, decimal social = 10m, decimal employer = 12m, decimal multiplier = 1.5m, decimal divisor = 200m, bool troncTaxable = false, decimal maxAdvance = 50m) =>
        new
        {
            requestId = id ?? Guid.NewGuid(), overtimeMultiplier = multiplier, incomeTaxPercent = tax, employeeSocialPercent = social, employerSocialPercent = employer,
            monthlyHoursDivisor = divisor, troncTaxable, maxAdvancePercent = maxAdvance, reasonCode = "HR",
        };

    /// <summary>Onaylı oran yoksa standart (sentetik) oranları önerip ikinci kişiyle onaylar; yürürlükteki oranı döner.</summary>
    public static async Task<RatesView> EnsureRates(HttpClient maker, HttpClient checker)
    {
        var active = await maker.GetAsync("/api/v1/hr/payroll/rates/active");
        if (active.StatusCode == HttpStatusCode.OK)
        {
            return (await active.Content.ReadFromJsonAsync<RatesView>())!;
        }

        await ProposeAndApprove(maker, checker, Rates());
        return (await maker.GetFromJsonAsync<RatesView>("/api/v1/hr/payroll/rates/active"))!;
    }

    public static async Task ProposeAndApprove(HttpClient maker, HttpClient checker, object body)
    {
        var created = await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<HrApi.IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/rates/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
    }

    public static async Task<Guid> Decide(HttpClient maker, string path, object body, HttpClient checker, bool approve = true)
    {
        var created = await maker.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<HrApi.IdResponse>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"{path}/{id}/decision", new { approve, reasonCode = "HR" })).StatusCode);
        return id;
    }

    public static async Task<List<PayrollLineView>> Lines(HttpClient client, Guid run)
    {
        var all = new List<PayrollLineView>();
        string? cursor = null;
        do
        {
            var page = (await client.GetFromJsonAsync<Page<PayrollLineView>>($"/api/v1/hr/payroll/runs/{run}/lines?limit=100{(cursor is null ? "" : $"&cursor={cursor}")}"))!;
            all.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);
        return all;
    }

    public static decimal R(decimal v) => decimal.Round(v, 2, MidpointRounding.ToEven);

    public static (int Year, int Month) Months(int back)
    {
        var d = DateTime.UtcNow.AddHours(3).AddMonths(-back);
        return (d.Year, d.Month);
    }
}

/// <summary>Spec 039 oranlar: oranlar yokken bordro/avans yok; dört göz; tek bekleyen; en yeni onaylı yürürlükte. Taze veritabanı.</summary>
public sealed class HrPayrollRatesApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Nothing_is_computed_without_approved_rates_and_rates_follow_four_eyes_with_one_pending()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(1);

        Assert.Equal(HttpStatusCode.Conflict, (await maker.GetAsync("/api/v1/hr/payroll/rates/active")).StatusCode);
        var (cy, cm) = HrPay.Months(0);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", new { requestId = Guid.NewGuid(), employeeId = employee, amount = 100m, installments = 1, firstYear = cy, firstMonth = cm, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = Guid.NewGuid(), year, month, reasonCode = "HR" })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates(tax: 101m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates(multiplier: 0.5m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates(divisor: 0m))).StatusCode);

        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates(id))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates(id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates(id, tax: 20m))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/rates", HrPay.Rates())).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/payroll/rates/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => checker.PostAsJsonAsync($"/api/v1/hr/payroll/rates/{id}/decision", new { approve = true, reasonCode = "HR" })));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        var active = (await maker.GetFromJsonAsync<RatesView>("/api/v1/hr/payroll/rates/active"))!;
        Assert.Equal(id, active.Id);
        Assert.Equal(15m, active.Rates.IncomeTaxPercent);

        await HrPay.ProposeAndApprove(maker, checker, HrPay.Rates(tax: 20m));
        Assert.Equal(20m, (await maker.GetFromJsonAsync<RatesView>("/api/v1/hr/payroll/rates/active"))!.Rates.IncomeTaxPercent);
        var list = (await maker.GetFromJsonAsync<Page<RatesView>>("/api/v1/hr/payroll/rates?limit=1"))!;
        Assert.NotNull(list.NextCursor);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.GetAsync("/api/v1/hr/payroll/rates?cursor=bozuk")).StatusCode);

        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_rates SET income_tax_percent = 1 WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_rates WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, "UPDATE hr.payroll_rates SET status = 'Pending' WHERE status = 'Approved'"));
    }
}

/// <summary>Spec 039 avans, kesinti, bahşiş ve bordro koşusu uçtan uca (gerçek PostgreSQL, sentetik veri).</summary>
public sealed class HrPayrollApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly decimal[] ExpectedShares = [33.33m, 33.33m, 33.34m];

    [Fact]
    public async Task Advance_respects_the_limit_needs_four_eyes_and_is_idempotent()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var rates = await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(0);
        var limit = HrPay.R(10_000m * rates.Rates.MaxAdvancePercent / 100m);
        object Body(Guid id, decimal amount, int installments = 3) => new { requestId = id, employeeId = employee, amount, installments, firstYear = year, firstMonth = month, reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(Guid.NewGuid(), limit + 0.01m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(Guid.NewGuid(), 100m, 25))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(Guid.NewGuid(), 100.005m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/advances", new { requestId = Guid.NewGuid(), employeeId = employee, amount = 100m, installments = 1, firstYear = year - 1, firstMonth = month, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await maker.PostAsJsonAsync("/api/v1/hr/advances", new { requestId = Guid.NewGuid(), employeeId = Guid.NewGuid(), amount = 100m, installments = 1, firstYear = year, firstMonth = month, reasonCode = "HR" })).StatusCode);

        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(id, limit))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(id, limit))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(id, limit - 1))).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.advances WHERE id = '{id}'"));

        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/advances/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/advances/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await checker.PostAsJsonAsync($"/api/v1/hr/advances/{id}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);

        var approved = (await maker.GetFromJsonAsync<Page<AdvanceView>>($"/api/v1/hr/advances?status=Approved&employeeId={employee}"))!;
        Assert.Equal(limit, Assert.Single(approved.Items).Amount);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.outbox_messages WHERE type LIKE '%StaffAdvanceApprovedV1%' AND payload::text LIKE '%{id}%'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.advances SET amount = 1 WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.advances WHERE id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.advances SET installments = 1, status = 'Approved' WHERE id = '{id}'"));
    }

    [Fact]
    public async Task Advances_cannot_exceed_the_cap_in_total_even_when_requested_in_parallel()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var rates = await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(0);
        var cap = HrPay.R(10_000m * rates.Rates.MaxAdvancePercent / 100m);
        object Body(decimal amount) => new { requestId = Guid.NewGuid(), employeeId = employee, amount, installments = 2, firstYear = year, firstMonth = month, reasonCode = "HR" };

        // Sıralı: tavanın yarısı iki kez geçer, üçüncüsü (kalan bakiye + yeni tutar > tavan) reddedilir.
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(cap / 2))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(cap / 2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(0.01m))).StatusCode);

        // Paralel: ikinci personel, her biri tavanın %60'ı olan 4 istek; en çok biri geçer.
        var (second, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        object SecondBody() => new { requestId = Guid.NewGuid(), employeeId = second, amount = HrPay.R(cap * 0.6m), installments = 2, firstYear = year, firstMonth = month, reasonCode = "HR" };
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => maker.PostAsJsonAsync("/api/v1/hr/advances", SecondBody())));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        var pending = (await maker.GetFromJsonAsync<Page<AdvanceView>>($"/api/v1/hr/advances?status=Pending&employeeId={second}"))!;
        Assert.Single(pending.Items);

        // Onayda da yeniden denetlenir: aynı personel için iki bekleyen yarı-tavan avansı varken ikisi de onaylanabilir (toplam tavan), üçüncü eklenemez.
        var first = (await maker.GetFromJsonAsync<Page<AdvanceView>>($"/api/v1/hr/advances?status=Pending&employeeId={employee}"))!;
        var approvals = await Task.WhenAll(first.Items.Select(a => checker.PostAsJsonAsync($"/api/v1/hr/advances/{a.Id}/decision", new { approve = true, reasonCode = "HR" })));
        Assert.All(approvals, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(0.01m))).StatusCode);
    }

    [Fact]
    public async Task Tronc_distributes_to_the_cent_for_active_staff_only_with_four_eyes()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var (a, _, _) = await HrApi.Hire(maker, hireDate: HrPay.OldHire);
        var (b, _, _) = await HrApi.Hire(maker, hireDate: HrPay.OldHire);
        var (c, _, _) = await HrApi.Hire(maker, hireDate: HrPay.OldHire);
        var gone = (await HrApi.Hire(maker, hireDate: HrPay.OldHire)).Id;
        Assert.Equal(HttpStatusCode.NoContent, (await maker.PostAsJsonAsync($"/api/v1/hr/employees/{gone}/terminate", new { date = DateOnly.FromDateTime(DateTime.UtcNow), reasonCode = "HR" })).StatusCode);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        object Body(Guid id, decimal total, params Guid[] who) =>
            new { requestId = id, businessDate = today, currency = "TRY", total, participants = who.Select(w => new { employeeId = w, weight = 1m }).ToArray(), reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(Guid.NewGuid(), 100m, a, gone))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(Guid.NewGuid(), 100m, a, a))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(Guid.NewGuid(), 0m, a))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(Guid.NewGuid(), 100m))).StatusCode);

        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(id, 100m, a, b, c))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(id, 100m, a, b, c))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/tronc", Body(id, 100.01m, a, b, c))).StatusCode);

        var pool = (await maker.GetFromJsonAsync<TroncView>($"/api/v1/hr/tronc/{id}"))!;
        Assert.Equal(100m, pool.Shares.Sum(s => s.Amount));
        Assert.Equal(ExpectedShares, pool.Shares.Select(s => s.Amount).Order().ToArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/tronc/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/tronc/{id}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await maker.GetAsync($"/api/v1/hr/tronc/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.outbox_messages WHERE type LIKE '%TroncDistributedV1%' AND payload::text LIKE '%{id}%'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.tronc_shares SET amount = 99 WHERE pool_id = '{id}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.tronc_shares WHERE pool_id = '{id}'"));
    }

    [Fact]
    public async Task Payroll_run_computes_net_pays_once_publishes_one_event_and_ledger_rows_are_immutable()
    {
        var maker = await HrApi.UserWith(api, [.. HrPay.Maker, .. HrPay.Payer]);
        var checker = await HrApi.UserWith(api, [.. HrPay.Checker, .. HrPay.Payer]);
        var payer = await HrApi.UserWith(api, HrPay.Payer);
        var rates = (await HrPay.EnsureRates(maker, checker)).Rates;
        var (employee, number, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(0);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Mesai (120 dk), bahşiş (90,00), avans (3000 / 3 taksit), kesinti (250).
        var overtimeId = await HrPay.Decide(maker, "/api/v1/hr/overtime", new { requestId = Guid.NewGuid(), employeeId = employee, workDate = today.AddDays(-1), minutes = 120, reasonCode = "HR" }, checker);
        var troncId = await HrPay.Decide(maker, "/api/v1/hr/tronc", new { requestId = Guid.NewGuid(), businessDate = today, currency = "TRY", total = 90m, participants = new[] { new { employeeId = employee, weight = 1m } }, reasonCode = "HR" }, checker);
        var advanceId = await HrPay.Decide(maker, "/api/v1/hr/advances", new { requestId = Guid.NewGuid(), employeeId = employee, amount = 3_000m, installments = 3, firstYear = year, firstMonth = month, reasonCode = "HR" }, checker);
        var deductionId = await HrPay.Decide(maker, "/api/v1/hr/deductions", new { requestId = Guid.NewGuid(), employeeId = employee, currency = "TRY", amount = 250m, year, month, label = "Ekipman", reasonCode = "HR" }, checker);

        var runId = Guid.NewGuid();
        var body = new { requestId = runId, year, month, reasonCode = "HR" };
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = Guid.NewGuid(), year = year + 1, month, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = runId, year, month = month == 1 ? 2 : month - 1, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = Guid.NewGuid(), year, month, reasonCode = "HR" })).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.payroll_runs WHERE id = '{runId}'"));

        var line = Assert.Single(await HrPay.Lines(maker, runId), l => l.EmployeeId == employee);
        var overtimePay = HrPay.R(10_000m * 120 * rates.OvertimeMultiplier / (rates.MonthlyHoursDivisor * 60m));
        var taxBase = 10_000m + overtimePay + (rates.TroncTaxable ? 90m : 0m);
        var tax = HrPay.R(taxBase * rates.IncomeTaxPercent / 100m);
        var social = HrPay.R((10_000m + overtimePay) * rates.EmployeeSocialPercent / 100m);
        Assert.Equal(number, line.EmployeeNumber);
        Assert.Equal((overtimePay, 90m, 1_000m, 250m, tax, social), (line.OvertimePay, line.TroncPay, line.AdvanceDeduction, line.OtherDeduction, line.IncomeTax, line.EmployeeSocial));
        Assert.Equal(10_000m + overtimePay + 90m - 1_000m - 250m - tax - social, line.Net);

        var run = (await maker.GetFromJsonAsync<PayrollRunView>($"/api/v1/hr/payroll/runs/{runId}"))!;
        Assert.Equal("Pending", run.Status);
        Assert.Equal((await HrPay.Lines(maker, runId)).Sum(l => l.Net), run.Totals.Sum(t => t.Net));
        var summary = (await maker.GetFromJsonAsync<Page<PayrollRunView>>("/api/v1/hr/payroll/runs?limit=5"))!;
        Assert.Equal(run.Totals.Sum(t => t.Net), summary.Items.Single(r => r.Id == runId).Totals.Sum(t => t.Net));

        // Dört göz ve ödeme sırası.
        Assert.Equal(HttpStatusCode.Conflict, (await payer.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/pay", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        var approvals = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/decision", new { approve = true, reasonCode = "HR" })));
        Assert.Equal(1, approvals.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(approvals.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        // Görev ayrımı: oluşturan ve onaylayan ödeyemez (yetkileri olsa bile); yalnız üçüncü kişi öder.
        var superAdmin = api.ClientFor(ApiFactory.SuperAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/pay", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/pay", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.payroll_runs WHERE id = '{runId}' AND paid_at IS NULL"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_runs SET paid_at = now(), paid_by = decided_by WHERE id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_runs SET paid_at = now(), paid_by = actor_id WHERE id = '{runId}'"));
        Assert.NotNull(superAdmin);
        var payments = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => payer.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/pay", new { reasonCode = "HR" })));
        Assert.Equal(1, payments.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        Assert.All(payments.Where(r => r.StatusCode != HttpStatusCode.NoContent), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.outbox_messages WHERE type LIKE '%PayrollPaidV1%' AND payload::text LIKE '%{runId}%'"));
        Assert.NotNull((await maker.GetFromJsonAsync<PayrollRunView>($"/api/v1/hr/payroll/runs/{runId}"))!.PaidAt);

        // Değer kayıtları değişmez; bağlantılar onaylı koşudan silinemez; ödenmiş koşu değiştirilemez.
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_lines SET net = net + 1 WHERE run_id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_lines WHERE run_id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_deduction_links WHERE run_id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_advance_recoveries WHERE run_id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_runs SET status = 'Rejected' WHERE id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_runs SET paid_at = now() WHERE id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_runs WHERE id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_lines SET net = 1 WHERE run_id = '{runId}'"));
        Assert.Equal(overtimeId, (Guid)(await HrApi.Scalar(api, $"SELECT overtime_id FROM hr.payroll_overtime_links WHERE run_id = '{runId}' AND overtime_id = '{overtimeId}'"))!);
        Assert.Equal(troncId, (Guid)(await HrApi.Scalar(api, $"SELECT pool_id FROM hr.payroll_tronc_links WHERE run_id = '{runId}' AND pool_id = '{troncId}'"))!);
        Assert.Equal(deductionId, (Guid)(await HrApi.Scalar(api, $"SELECT deduction_id FROM hr.payroll_deduction_links WHERE run_id = '{runId}'"))!);
        Assert.Equal(1, await HrApi.Scalar(api, $"SELECT installment_no FROM hr.payroll_advance_recoveries WHERE run_id = '{runId}' AND advance_id = '{advanceId}'"));
    }

    [Fact]
    public async Task Rejecting_a_run_releases_its_items_and_a_rates_change_blocks_approval()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 20_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(1);
        var deduction = await HrPay.Decide(maker, "/api/v1/hr/deductions", new { requestId = Guid.NewGuid(), employeeId = employee, currency = "TRY", amount = 400m, year, month, label = "Kıyafet", reasonCode = "HR" }, checker);

        var first = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = first, year, month, reasonCode = "HR" })).StatusCode);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.payroll_deduction_links WHERE deduction_id = '{deduction}'"));

        // Oranlar değişti: eski koşu onaylanamaz; reddedilince kalemler serbest kalır ve yeni koşu yeni oranlarla oluşur.
        await HrPay.ProposeAndApprove(maker, checker, HrPay.Rates(tax: 17m, social: 9m));
        var blocked = await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{first}/decision", new { approve = true, reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{first}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);
        Assert.Equal(0L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.payroll_deduction_links WHERE deduction_id = '{deduction}'"));
        Assert.Equal(HttpStatusCode.Conflict, (await (await HrApi.UserWith(api, HrPay.Payer)).PostAsJsonAsync($"/api/v1/hr/payroll/runs/{first}/pay", new { reasonCode = "HR" })).StatusCode);

        var second = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = second, year, month, reasonCode = "HR" })).StatusCode);
        var line = Assert.Single(await HrPay.Lines(maker, second), l => l.EmployeeId == employee);
        Assert.Equal(400m, line.OtherDeduction);
        Assert.Equal(HrPay.R(20_000m * 17m / 100m), line.IncomeTax);
        Assert.Equal(HrPay.R(20_000m * 9m / 100m), line.EmployeeSocial);
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.payroll_deduction_links WHERE deduction_id = '{deduction}' AND run_id = '{second}'"));
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{second}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_runs SET rates_id = '{Guid.NewGuid()}' WHERE id = '{second}'"));
        Assert.Equal(HttpStatusCode.NotFound, (await maker.GetAsync($"/api/v1/hr/payroll/runs/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.GetAsync($"/api/v1/hr/payroll/runs/{second}/lines?cursor=x")).StatusCode);
    }

    [Fact]
    public async Task Deductions_need_four_eyes_and_are_validated()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var (employee, _, _) = await HrApi.Hire(maker, hireDate: HrPay.OldHire);
        object Body(Guid id, decimal amount, string currency = "TRY", string label = "Ceza") => new { requestId = id, employeeId = employee, currency, amount, year = 2026, month = 5, label, reasonCode = "HR" };

        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/deductions", Body(Guid.NewGuid(), 0m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/deductions", Body(Guid.NewGuid(), 10m, "JPY"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/deductions", Body(Guid.NewGuid(), 10m, "TRY", " "))).StatusCode);
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/deductions", Body(id, 10m))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/deductions", Body(id, 10m))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/deductions", Body(id, 11m))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/deductions/{id}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/deductions/{id}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);
        var rejected = (await maker.GetFromJsonAsync<Page<DeductionView>>($"/api/v1/hr/deductions?status=Rejected&employeeId={employee}"))!;
        Assert.Equal("Rejected", Assert.Single(rejected.Items).Status);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.deductions SET status = 'Approved' WHERE id = '{id}'"));
    }
}

/// <summary>Negatif net: koşu hiç oluşmaz (taze veritabanı; kirli kalem diğer testleri etkilemesin).</summary>
public sealed class HrPayrollNegativeApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Negative_net_pay_defers_the_deduction_of_that_line_and_the_run_is_still_created()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        await HrPay.EnsureRates(maker, checker);
        var (employee, number, _) = await HrApi.Hire(maker, gross: 1_000m, hireDate: HrPay.OldHire);
        var (other, otherNumber, _) = await HrApi.Hire(maker, gross: 2_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(1);
        var deductionId = await HrPay.Decide(maker, "/api/v1/hr/deductions", new { requestId = Guid.NewGuid(), employeeId = employee, currency = "TRY", amount = 5_000m, year, month, label = "Borç", reasonCode = "HR" }, checker);

        var runId = Guid.NewGuid();
        var response = await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = runId, year, month, reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var lines = await HrPay.Lines(maker, runId);
        Assert.Equal(0m, lines.Single(l => l.EmployeeId == employee).OtherDeduction);
        Assert.True(lines.Single(l => l.EmployeeId == employee).Net > 0);
        Assert.Contains(lines, l => l.EmployeeId == other && l.EmployeeNumber == otherNumber);
        var run = (await maker.GetFromJsonAsync<PayrollRunView>($"/api/v1/hr/payroll/runs/{runId}"))!;
        var deferral = Assert.Single(run.Deferrals!);
        Assert.Equal(("Deduction", deductionId, number, "NegativeNet", 5_000m), (deferral.Kind, deferral.ItemId, deferral.EmployeeNumber, deferral.Reason, deferral.Amount));
        Assert.Equal(0L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.payroll_deduction_links WHERE run_id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_deferrals SET amount = 1 WHERE run_id = '{runId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_deferrals WHERE run_id = '{runId}'"));
    }
}

/// <summary>Denetim 2026-12-05: ayrılan personelin kalemi satır açmaz; iptal dört gözlüdür; onayda personel yeniden denetlenir.</summary>
public sealed class HrPayrollSeparationApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] CancelMaker = ["hr.payroll_cancellations:request", "hr.payroll_cancellations:view"];
    private static readonly string[] CancelChecker = ["hr.payroll_cancellations:approve"];

    [Fact]
    public async Task Approved_advance_of_a_departed_employee_opens_no_line_and_can_be_cancelled_with_four_eyes()
    {
        var maker = await HrApi.UserWith(api, [.. HrPay.Maker, .. CancelMaker]);
        var checker = await HrApi.UserWith(api, [.. HrPay.Checker, .. CancelChecker]);
        await HrPay.EnsureRates(maker, checker);
        var (stayer, _, _) = await HrApi.Hire(maker, gross: 5_000m, hireDate: HrPay.OldHire);
        var (leaver, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(0);
        var advanceId = await HrPay.Decide(maker, "/api/v1/hr/advances", new { requestId = Guid.NewGuid(), employeeId = leaver, amount = 3_000m, installments = 3, firstYear = year, firstMonth = month, reasonCode = "HR" }, checker);
        Assert.Equal(HttpStatusCode.NoContent, (await maker.PostAsJsonAsync($"/api/v1/hr/employees/{leaver}/terminate", new { date = $"{year}-{month:00}-01", reasonCode = "HR" })).StatusCode);

        // Ayrılan personelin onaylı avansı bordroda satır açmaz; ertelenir.
        var firstRun = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = firstRun, year, month, reasonCode = "HR" })).StatusCode);
        Assert.DoesNotContain(await HrPay.Lines(maker, firstRun), l => l.EmployeeId == leaver);
        var deferral = Assert.Single((await maker.GetFromJsonAsync<PayrollRunView>($"/api/v1/hr/payroll/runs/{firstRun}"))!.Deferrals!, d => d.ItemId == advanceId);
        Assert.Equal(("Advance", "NoContract", 1), (deferral.Kind, deferral.Reason, deferral.InstallmentNo));
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{firstRun}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);

        // İptal: açık koşu yokken talep edilir, kendi talebini onaylayamaz, ikinci kişi onaylar.
        var requestId = Guid.NewGuid();
        var body = new { requestId, kind = "Advance", itemId = advanceId, reasonCode = "HR" };
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/cancellations", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/cancellations", body)).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/cancellations", new { requestId = Guid.NewGuid(), kind = "Advance", itemId = advanceId, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.PostAsJsonAsync($"/api/v1/hr/payroll/cancellations/{requestId}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await checker.PostAsJsonAsync("/api/v1/hr/payroll/cancellations", new { requestId = Guid.NewGuid(), kind = "Advance", itemId = advanceId, reasonCode = "HR" })).StatusCode); // yetkisiz
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/cancellations/{requestId}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        var listed = (await maker.GetFromJsonAsync<Page<CancellationView>>("/api/v1/hr/payroll/cancellations?status=Approved"))!.Items.Single(c => c.Id == requestId);
        Assert.Equal((3_000m, "TRY", leaver), (listed.Remaining, listed.Currency, listed.EmployeeId));

        // İptal sonrası kalem artık ertelenenler arasında bile değildir; değer kaydı silinmez/değişmez.
        var secondRun = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = secondRun, year, month, reasonCode = "HR" })).StatusCode);
        Assert.DoesNotContain((await maker.GetFromJsonAsync<PayrollRunView>($"/api/v1/hr/payroll/runs/{secondRun}"))!.Deferrals!, d => d.ItemId == advanceId);
        Assert.Contains(await HrPay.Lines(maker, secondRun), l => l.EmployeeId == stayer);
        Assert.NotNull(await HrApi.Exec(api, $"UPDATE hr.payroll_item_cancellations SET remaining = 1 WHERE id = '{requestId}'"));
        Assert.NotNull(await HrApi.Exec(api, $"DELETE FROM hr.payroll_item_cancellations WHERE id = '{requestId}'"));
        Assert.Equal(1L, await HrApi.Scalar(api, $"SELECT count(*) FROM hr.advances WHERE id = '{advanceId}' AND status = 'Approved'"));
    }

    [Fact]
    public async Task Item_linked_to_an_open_run_cannot_be_cancelled()
    {
        var maker = await HrApi.UserWith(api, [.. HrPay.Maker, .. CancelMaker]);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(3);
        var deductionId = await HrPay.Decide(maker, "/api/v1/hr/deductions", new { requestId = Guid.NewGuid(), employeeId = employee, currency = "TRY", amount = 100m, year, month, label = "Ekipman", reasonCode = "HR" }, checker);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = Guid.NewGuid(), year, month, reasonCode = "HR" })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/cancellations", new { requestId = Guid.NewGuid(), kind = "Deduction", itemId = deductionId, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/cancellations", new { requestId = Guid.NewGuid(), kind = "Nope", itemId = deductionId, reasonCode = "HR" })).StatusCode);
    }

    [Fact]
    public async Task Approval_rechecks_that_the_employee_is_still_employed()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(2);
        var runId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = runId, year, month, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await maker.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/terminate", new { date = $"{year}-{month:00}-01", reasonCode = "HR" })).StatusCode);

        var refused = await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/decision", new { approve = true, reasonCode = "HR" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("Hr.PayrollStaffChanged", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("Pending", (await maker.GetFromJsonAsync<PayrollRunView>($"/api/v1/hr/payroll/runs/{runId}"))!.Status);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{runId}/decision", new { approve = false, reasonCode = "HR" })).StatusCode); // ret serbesttir
    }
}

/// <summary>Avans kalan bakiyesi yalnız ÖDENMİŞ bordro geri alımlarıyla düşer; bekleyen/reddedilen bordro bakiyeyi azaltmaz. Taze veritabanı (dönem çakışması olmasın).</summary>
public sealed class HrPayrollAdvanceBalanceApiTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Only_paid_payroll_recoveries_reduce_the_outstanding_advance_balance()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var payer = await HrApi.UserWith(api, HrPay.Payer);
        var rates = await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(0);
        var cap = HrPay.R(10_000m * rates.Rates.MaxAdvancePercent / 100m);
        object Body(decimal amount) => new { requestId = Guid.NewGuid(), employeeId = employee, amount, installments = 2, firstYear = year, firstMonth = month, reasonCode = "HR" };

        await HrPay.Decide(maker, "/api/v1/hr/advances", Body(cap), checker);
        var run = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = run, year, month, reasonCode = "HR" })).StatusCode);

        // Bekleyen bordro: taksit henüz kesilmedi, avans tam açık.
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(0.01m))).StatusCode);

        // Reddedilen bordro: bağlantılar serbest, avans yine tam açık.
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{run}/decision", new { approve = false, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(0.01m))).StatusCode);

        // Ödenmiş bordro: kesilen 1. taksit bakiyeden düşer ve yeni avansa yer açar.
        var paid = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/payroll/runs", new { requestId = paid, year, month, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await checker.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{paid}/decision", new { approve = true, reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(0.01m))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await payer.PostAsJsonAsync($"/api/v1/hr/payroll/runs/{paid}/pay", new { reasonCode = "HR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(HrPay.R(cap / 2)))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(cap))).StatusCode);
    }

    [Fact]
    public async Task Outstanding_balance_is_summed_per_contract_currency_only()
    {
        var maker = await HrApi.UserWith(api, HrPay.Maker);
        var checker = await HrApi.UserWith(api, HrPay.Checker);
        var rates = await HrPay.EnsureRates(maker, checker);
        var (employee, _, _) = await HrApi.Hire(maker, gross: 10_000m, hireDate: HrPay.OldHire);
        var (year, month) = HrPay.Months(0);
        var cap = HrPay.R(10_000m * rates.Rates.MaxAdvancePercent / 100m);
        object Body(decimal amount) => new { requestId = Guid.NewGuid(), employeeId = employee, amount, installments = 2, firstYear = year, firstMonth = month, reasonCode = "HR" };

        await HrPay.Decide(maker, "/api/v1/hr/advances", Body(cap), checker);
        // Sözleşme para birimi değişti: önceki TRY avansı yeni (EUR) bakiyeye eklenmez.
        var define = await maker.PostAsJsonAsync($"/api/v1/hr/employees/{employee}/contracts", new
        {
            requestId = Guid.NewGuid(),
            contract = new { position = "Krupiye", department = "Oyun", kind = "Permanent", startDate = DateOnly.FromDateTime(DateTime.UtcNow), endDate = (DateOnly?)null, currency = "EUR", monthlyGross = 10_000m },
            reasonCode = "HR",
        });
        Assert.Equal(HttpStatusCode.Created, define.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maker.PostAsJsonAsync("/api/v1/hr/advances", Body(cap))).StatusCode);
    }
}
