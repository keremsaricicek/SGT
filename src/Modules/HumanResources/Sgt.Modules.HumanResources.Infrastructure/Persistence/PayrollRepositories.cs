using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

/// <summary>Karar tablosu sorgularının ortak süzgeci: durum, personel, imleç (yeniden eskiye). Hepsi SQL'de.</summary>
internal static class DecisionQuery
{
    public static IQueryable<T> Page<T>(IQueryable<T> source, TenantId tenantId, DecisionPageRequest page, Func<IQueryable<T>, EmployeeId, IQueryable<T>>? byEmployee = null)
        where T : DecisionRow
    {
        var query = source.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.EmployeeId is { } employee && byEmployee is not null)
        {
            query = byEmployee(query, employee);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take);
    }

    public static void CopyNew(DecisionRow row, DecisionRecord record)
    {
        row.TenantId = record.TenantId.Value;
        row.Id = record.Id;
        row.RequestedAt = record.RequestedAt;
        AuditMapping.Copy(record.RequestAudit, row);
        AuditMapping.CopyDecision(record.Decision, record.DecisionAudit, row);
    }
}

internal sealed class PayrollRatesRepository(HrDbContext db) : IPayrollRatesRepository
{
    private readonly Dictionary<Guid, PayrollRatesRow> _tracked = [];

    public async Task<PayrollRates?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.PayrollRates.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public async Task<PayrollRates?> Active(TenantId tenantId, CancellationToken ct)
    {
        var row = await db.PayrollRates.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.Status == "Approved")
            .OrderByDescending(r => r.DecidedAt).ThenByDescending(r => r.Id).FirstOrDefaultAsync(ct);
        return row is null ? null : ToDomain(row);
    }

    public Task<bool> HasPending(TenantId tenantId, CancellationToken ct) =>
        db.PayrollRates.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Status == "Pending", ct);

    public void Add(PayrollRates r)
    {
        var row = new PayrollRatesRow
        {
            OvertimeMultiplier = r.OvertimeMultiplier, IncomeTaxPercent = r.IncomeTaxPercent, EmployeeSocialPercent = r.EmployeeSocialPercent, EmployerSocialPercent = r.EmployerSocialPercent,
            MonthlyHoursDivisor = r.MonthlyHoursDivisor, TroncTaxable = r.TroncTaxable, MaxAdvancePercent = r.MaxAdvancePercent,
        };
        DecisionQuery.CopyNew(row, r);
        db.PayrollRates.Add(row);
    }

    public void SaveDecision(PayrollRates r) => AuditMapping.CopyDecision(r.Decision, r.DecisionAudit, _tracked[r.Id]);

    public async Task<IReadOnlyList<PayrollRates>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (await DecisionQuery.Page(db.PayrollRates, tenantId, page).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    internal static PayrollRates ToDomain(PayrollRatesRow r) =>
        PayrollRates.Restore(
            r.Id, new TenantId(r.TenantId), r.OvertimeMultiplier, r.IncomeTaxPercent, r.EmployeeSocialPercent, r.EmployerSocialPercent, r.MonthlyHoursDivisor, r.TroncTaxable, r.MaxAdvancePercent,
            AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class AdvanceRepository(HrDbContext db) : IAdvanceRepository
{
    private readonly Dictionary<Guid, AdvanceRow> _tracked = [];

    public async Task<Advance?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Advances.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(Advance a)
    {
        var row = new AdvanceRow { EmployeeId = a.EmployeeId.Value, Currency = a.Currency, Amount = a.Amount, Installments = a.Installments, FirstYear = a.FirstYear, FirstMonth = a.FirstMonth };
        DecisionQuery.CopyNew(row, a);
        db.Advances.Add(row);
    }

    public async Task LockEmployee(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        // Açık transaction'a bağlı kilit; HrUnitOfWork.Commit aynı transaction'ı yazımla birlikte tamamlar.
        await db.Database.BeginTransactionAsync(ct);
        var key = $"hr-advance:{tenantId.Value}:{employeeId.Value}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public async Task<decimal> Outstanding(TenantId tenantId, EmployeeId employeeId, string currency, Guid? except, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var open = db.Advances.AsNoTracking().Where(a => a.TenantId == tenant && a.EmployeeId == employeeId.Value && a.Currency == currency && (a.Status == "Pending" || a.Status == "Approved") && (except == null || a.Id != except)
            && !db.PayrollCancellations.Any(c => c.TenantId == a.TenantId && c.ItemKind == "Advance" && c.ItemId == a.Id && c.Status == "Approved"));
        var total = await open.SumAsync(a => (decimal?)a.Amount, ct) ?? 0m;
        var recovered = await db.AdvanceRecoveries.AsNoTracking().Where(r => r.TenantId == tenant && open.Any(a => a.Id == r.AdvanceId) && db.PayrollRuns.Any(p => p.TenantId == r.TenantId && p.Id == r.RunId && p.PaidAt != null)).SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        return total - recovered;
    }

    public void SaveDecision(Advance a) => AuditMapping.CopyDecision(a.Decision, a.DecisionAudit, _tracked[a.Id]);

    public async Task<IReadOnlyList<Advance>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (await DecisionQuery.Page(db.Advances, tenantId, page, (q, e) => q.Where(r => r.EmployeeId == e.Value)).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static Advance ToDomain(AdvanceRow r) =>
        Advance.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.Currency, r.Amount, r.Installments, r.FirstYear, r.FirstMonth,
            AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class DeductionRepository(HrDbContext db) : IDeductionRepository
{
    private readonly Dictionary<Guid, DeductionRow> _tracked = [];

    public async Task<Deduction?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Deductions.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(Deduction d)
    {
        var row = new DeductionRow { EmployeeId = d.EmployeeId.Value, Currency = d.Currency, Amount = d.Amount, Year = d.Year, Month = d.Month, Label = d.Label };
        DecisionQuery.CopyNew(row, d);
        db.Deductions.Add(row);
    }

    public void SaveDecision(Deduction d) => AuditMapping.CopyDecision(d.Decision, d.DecisionAudit, _tracked[d.Id]);

    public async Task<IReadOnlyList<Deduction>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (await DecisionQuery.Page(db.Deductions, tenantId, page, (q, e) => q.Where(r => r.EmployeeId == e.Value)).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static Deduction ToDomain(DeductionRow r) =>
        Deduction.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.Currency, r.Amount, r.Year, r.Month, r.Label,
            AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class TroncRepository(HrDbContext db) : ITroncRepository
{
    private readonly Dictionary<Guid, TroncPoolRow> _tracked = [];

    public async Task<TroncPool?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.TroncPools.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        var shares = await db.TroncShares.AsNoTracking().Where(s => s.TenantId == tenantId.Value && s.PoolId == id).OrderBy(s => s.EmployeeId).ToListAsync(ct);
        return ToDomain(row, shares);
    }

    public void Add(TroncPool p)
    {
        var row = new TroncPoolRow { BusinessDate = p.BusinessDate, Currency = p.Currency, Total = p.Total };
        DecisionQuery.CopyNew(row, p);
        db.TroncPools.Add(row);
        foreach (var s in p.Shares)
        {
            db.TroncShares.Add(new TroncShareRow { TenantId = p.TenantId.Value, PoolId = p.Id, EmployeeId = s.EmployeeId.Value, Weight = s.Weight, Amount = s.Amount });
        }
    }

    public void SaveDecision(TroncPool p) => AuditMapping.CopyDecision(p.Decision, p.DecisionAudit, _tracked[p.Id]);

    public async Task<IReadOnlyList<TroncPool>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var rows = await DecisionQuery.Page(db.TroncPools, tenantId, page).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var shares = (await db.TroncShares.AsNoTracking().Where(s => s.TenantId == tenantId.Value && ids.Contains(s.PoolId)).ToListAsync(ct)).ToLookup(s => s.PoolId);
        return rows.Select(r => ToDomain(r, shares[r.Id].OrderBy(s => s.EmployeeId).ToList())).ToList();
    }

    private static TroncPool ToDomain(TroncPoolRow r, IReadOnlyList<TroncShareRow> shares) =>
        TroncPool.Restore(
            r.Id, new TenantId(r.TenantId), r.BusinessDate, r.Currency, r.Total, shares.Select(s => new TroncShare(new EmployeeId(s.EmployeeId), s.Weight, s.Amount)).ToList(),
            AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class PayrollRunRepository(HrDbContext db) : IPayrollRunRepository
{
    private readonly Dictionary<Guid, PayrollRunRow> _tracked = [];

    public async Task<PayrollRun?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.PayrollRuns.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        var rates = await db.PayrollRates.AsNoTracking().SingleAsync(r => r.TenantId == tenantId.Value && r.Id == row.RatesId, ct);
        var lines = await db.PayrollLines.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == id).OrderBy(l => l.LineNo).ToListAsync(ct);
        var recoveries = await db.AdvanceRecoveries.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == id).OrderBy(l => l.AdvanceId).ThenBy(l => l.InstallmentNo).ToListAsync(ct);
        var deductions = await db.DeductionLinks.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == id).Select(l => l.DeductionId).ToListAsync(ct);
        var tronc = await db.TroncLinks.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == id).Select(l => l.PoolId).ToListAsync(ct);
        var overtime = await db.OvertimeLinks.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == id).Select(l => l.OvertimeId).ToListAsync(ct);
        var deferrals = await db.PayrollDeferrals.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == id).OrderBy(l => l.Kind).ThenBy(l => l.EmployeeNumber).ThenBy(l => l.ItemId).ToListAsync(ct);
        var links = new PayrollLinks(recoveries.Select(x => new AdvanceRecovery(x.AdvanceId, x.InstallmentNo, new EmployeeId(x.EmployeeId), x.Amount)).ToList(), deductions, tronc, overtime);
        return PayrollRun.Restore(
            row.Id, new TenantId(row.TenantId), row.Year, row.Month, PayrollRatesRepository.ToDomain(rates), lines.Select(ToLine).ToList(), links,
            deferrals.Select(d => new PayrollDeferral(d.Kind, d.ItemId, d.InstallmentNo, new EmployeeId(d.EmployeeId), d.EmployeeNumber, d.Currency, d.Amount, d.Reason)).ToList(),
            AuditMapping.ToAudit(row), row.RequestedAt, AuditMapping.FourEyes(row), AuditMapping.Decision(row), row.PaidAt, PaidAudit(row));
    }

    public void Add(PayrollRun run)
    {
        var row = new PayrollRunRow { Year = run.Year, Month = run.Month, RatesId = run.Rates.Id };
        DecisionQuery.CopyNew(row, run);
        db.PayrollRuns.Add(row);
        var tenant = run.TenantId.Value;
        var lineNo = 0;
        foreach (var l in run.Lines)
        {
            db.PayrollLines.Add(new PayrollLineRow
            {
                TenantId = tenant, RunId = run.Id, LineNo = ++lineNo, EmployeeId = l.EmployeeId.Value, EmployeeNumber = l.EmployeeNumber, Currency = l.Currency, Gross = l.Gross,
                OvertimeMinutes = l.OvertimeMinutes, OvertimePay = l.OvertimePay, TroncPay = l.TroncPay, AdvanceDeduction = l.AdvanceDeduction, OtherDeduction = l.OtherDeduction,
                IncomeTax = l.IncomeTax, EmployeeSocial = l.EmployeeSocial, EmployerSocial = l.EmployerSocial, Net = l.Net,
            });
        }

        foreach (var a in run.Links.Advances)
        {
            db.AdvanceRecoveries.Add(new AdvanceRecoveryRow { TenantId = tenant, AdvanceId = a.AdvanceId, InstallmentNo = a.InstallmentNo, RunId = run.Id, EmployeeId = a.EmployeeId.Value, Amount = a.Amount });
        }

        db.DeductionLinks.AddRange(run.Links.Deductions.Select(d => new DeductionLinkRow { TenantId = tenant, DeductionId = d, RunId = run.Id }));
        db.TroncLinks.AddRange(run.Links.TroncPools.Select(p => new TroncLinkRow { TenantId = tenant, PoolId = p, RunId = run.Id }));
        db.OvertimeLinks.AddRange(run.Links.Overtime.Select(o => new OvertimeLinkRow { TenantId = tenant, OvertimeId = o, RunId = run.Id }));
        db.PayrollDeferrals.AddRange(run.Deferrals.Select(d => new PayrollDeferralRow
        {
            TenantId = tenant, RunId = run.Id, Kind = d.Kind, ItemId = d.ItemId, InstallmentNo = d.InstallmentNo, EmployeeId = d.EmployeeId.Value, EmployeeNumber = d.EmployeeNumber,
            Currency = d.Currency, Amount = d.Amount, Reason = d.Reason,
        }));
    }

    public void Save(PayrollRun run)
    {
        var row = _tracked[run.Id];
        AuditMapping.CopyDecision(run.Decision, run.DecisionAudit, row);
        row.PaidAt = run.PaidAt;
        row.PaidBy = run.PaidAudit?.Actor.Value;
        row.PaidTerminal = run.PaidAudit?.Terminal;
        row.PaidReasonCode = run.PaidAudit?.Reason.Value;
        row.PaidCorrelationId = run.PaidAudit?.CorrelationId;
    }

    public Task<bool> ActiveExists(TenantId tenantId, int year, int month, CancellationToken ct) =>
        db.PayrollRuns.AsNoTracking().AnyAsync(r => r.TenantId == tenantId.Value && r.Year == year && r.Month == month && (r.Status == "Pending" || r.Status == "Approved"), ct);

    public async Task<IReadOnlyList<PayrollRunSummary>> List(TenantId tenantId, PayrollRunPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var rows = await DecisionQuery.Page(db.PayrollRuns, tenantId, new DecisionPageRequest(page.Status, null, page.BeforeAt, page.BeforeId, page.Take)).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var sums = await db.PayrollLines.AsNoTracking().Where(l => l.TenantId == tenantId.Value && ids.Contains(l.RunId))
            .GroupBy(l => new { l.RunId, l.Currency })
            .Select(g => new
            {
                g.Key.RunId, g.Key.Currency, Count = g.Count(), Gross = g.Sum(l => l.Gross), Overtime = g.Sum(l => l.OvertimePay), Tronc = g.Sum(l => l.TroncPay),
                Advance = g.Sum(l => l.AdvanceDeduction), Other = g.Sum(l => l.OtherDeduction), Tax = g.Sum(l => l.IncomeTax), Social = g.Sum(l => l.EmployeeSocial),
                Employer = g.Sum(l => l.EmployerSocial), Net = g.Sum(l => l.Net),
            }).ToListAsync(ct);
        var byRun = sums.ToLookup(s => s.RunId);
        return rows.Select(r => new PayrollRunSummary(
            r.Id, r.Year, r.Month, r.Status, r.RatesId, r.ActorId, r.RequestedAt, r.DecidedBy, r.PaidAt,
            byRun[r.Id].OrderBy(s => s.Currency, StringComparer.Ordinal)
                .Select(s => new PayrollTotalDto(s.Currency, s.Count, s.Gross, s.Overtime, s.Tronc, s.Advance, s.Other, s.Tax, s.Social, s.Employer, s.Net)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<(int LineNo, PayrollLine Line)>> Lines(TenantId tenantId, Guid runId, long? afterLineNo, int take, CancellationToken ct)
    {
        var query = db.PayrollLines.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.RunId == runId);
        if (afterLineNo is { } after)
        {
            query = query.Where(l => l.LineNo > after);
        }

        return (await query.OrderBy(l => l.LineNo).Take(take).ToListAsync(ct)).Select(l => (l.LineNo, ToLine(l))).ToList();
    }

    private static PayrollLine ToLine(PayrollLineRow l) =>
        new(new EmployeeId(l.EmployeeId), l.EmployeeNumber, l.Currency, l.Gross, l.OvertimeMinutes, l.OvertimePay, l.TroncPay, l.AdvanceDeduction, l.OtherDeduction, l.IncomeTax, l.EmployeeSocial, l.EmployerSocial, l.Net);

    private static AuditContext? PaidAudit(PayrollRunRow r) =>
        r.PaidBy is { } by && r.PaidTerminal is not null && r.PaidReasonCode is not null && r.PaidCorrelationId is { } c
            ? new AuditContext(new UserId(by), r.PaidTerminal, ReasonCode.Of(r.PaidReasonCode), c)
            : null;
}

/// <summary>
/// Bordro girdi okuyucu. Dönemde çalışan (işe giriş ≤ dönem sonu, çıkış yok veya ≥ dönem sonu) personel ve o tarihte geçerli en yeni sözleşme;
/// onaylı ve bordroya bağlanmamış mesai/kesinti/bahşiş; dönemi gelmiş ve taksiti kalmış avanslar. Süzme SQL'dedir.
/// </summary>
internal sealed class PayrollInputReader(HrDbContext db) : IPayrollInputReader
{
    public async Task<PayrollInputs> Read(TenantId tenantId, PayrollRates rates, int year, int month, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var last = PayrollPeriod.Last(year, month);
        var key = (year * 12) + month;

        var staff = await (
            from c in db.Contracts.AsNoTracking()
            join e in db.Employees.AsNoTracking() on new { c.TenantId, Id = c.EmployeeId } equals new { e.TenantId, e.Id }
            where c.TenantId == tenant && c.StartDate <= last && (c.EndDate == null || c.EndDate >= last)
                && e.HireDate <= last && (e.TerminationDate == null || e.TerminationDate >= last)
                && !db.Contracts.Any(o => o.TenantId == c.TenantId && o.EmployeeId == c.EmployeeId && o.StartDate <= last && (o.EndDate == null || o.EndDate >= last)
                    && (o.StartDate > c.StartDate || (o.StartDate == c.StartDate && (o.CreatedAt > c.CreatedAt || (o.CreatedAt == c.CreatedAt && o.Id.CompareTo(c.Id) > 0)))))
            orderby e.Number
            select new { c.EmployeeId, e.Number, c.Currency, c.MonthlyGross }).ToListAsync(ct);

        var overtime = await db.Overtime.AsNoTracking()
            .Where(o => o.TenantId == tenant && o.Status == "Approved" && o.WorkDate <= last && !db.OvertimeLinks.Any(l => l.TenantId == o.TenantId && l.OvertimeId == o.Id))
            .Select(o => new { o.Id, o.EmployeeId, o.Minutes }).ToListAsync(ct);

        var deductions = await (
            from d in db.Deductions.AsNoTracking()
            join e in db.Employees.AsNoTracking() on new { d.TenantId, Id = d.EmployeeId } equals new { e.TenantId, e.Id }
            where d.TenantId == tenant && d.Status == "Approved" && (d.Year * 12) + d.Month <= key
                && !db.DeductionLinks.Any(l => l.TenantId == d.TenantId && l.DeductionId == d.Id)
                && !db.PayrollCancellations.Any(c => c.TenantId == d.TenantId && c.ItemKind == "Deduction" && c.ItemId == d.Id && c.Status == "Approved")
            select new { d.Id, d.EmployeeId, e.Number, d.Currency, d.Amount }).ToListAsync(ct);

        var advances = await (
            from a in db.Advances.AsNoTracking()
            join e in db.Employees.AsNoTracking() on new { a.TenantId, Id = a.EmployeeId } equals new { e.TenantId, e.Id }
            where a.TenantId == tenant && a.Status == "Approved" && (a.FirstYear * 12) + a.FirstMonth <= key
            let recovered = db.AdvanceRecoveries.Count(r => r.TenantId == a.TenantId && r.AdvanceId == a.Id)
            where recovered < a.Installments
                && !db.PayrollCancellations.Any(c => c.TenantId == a.TenantId && c.ItemKind == "Advance" && c.ItemId == a.Id && c.Status == "Approved")
            select new { a.Id, a.EmployeeId, e.Number, a.Currency, a.Amount, a.Installments, Recovered = recovered, Terminated = e.TerminationDate }).ToListAsync(ct);

        var pools = await db.TroncPools.AsNoTracking()
            .Where(p => p.TenantId == tenant && p.Status == "Approved" && p.BusinessDate <= last && !db.TroncLinks.Any(l => l.TenantId == p.TenantId && l.PoolId == p.Id))
            .Select(p => new { p.Id, p.Currency }).ToListAsync(ct);
        var poolIds = pools.Select(p => p.Id).ToList();
        var shares = await (
            from s in db.TroncShares.AsNoTracking()
            join e in db.Employees.AsNoTracking() on new { s.TenantId, Id = s.EmployeeId } equals new { e.TenantId, e.Id }
            where s.TenantId == tenant && poolIds.Contains(s.PoolId)
            orderby e.Number
            select new { s.PoolId, s.EmployeeId, e.Number, s.Amount }).ToListAsync(ct);
        var sharesByPool = shares.ToLookup(s => s.PoolId);

        return new PayrollInputs(
            rates,
            staff.Select(s => new PayrollEmployeeInput(new EmployeeId(s.EmployeeId), s.Number, s.Currency, s.MonthlyGross)).ToList(),
            overtime.Select(o => new PendingOvertime(o.Id, new EmployeeId(o.EmployeeId), o.Minutes)).ToList(),
            deductions.Select(d => new PendingDeduction(d.Id, new EmployeeId(d.EmployeeId), d.Number, d.Currency, d.Amount)).ToList(),
            pools.Select(p => new PendingTronc(p.Id, p.Currency, sharesByPool[p.Id].Select(s => (new EmployeeId(s.EmployeeId), s.Number, s.Amount)).ToList())).ToList(),
            advances.Select(a => new PendingAdvance(
                a.Id, new EmployeeId(a.EmployeeId), a.Number, a.Currency, a.Amount, a.Installments, a.Recovered, a.Terminated is { } t && t.Year == year && t.Month == month)).ToList());
    }
}

internal sealed class PayrollCancellationRepository(HrDbContext db) : IPayrollCancellationRepository
{
    private readonly Dictionary<Guid, PayrollCancellationRow> _tracked = [];

    public async Task<PayrollItemCancellation?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.PayrollCancellations.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public async Task<CancellableItem?> FindItem(TenantId tenantId, PayrollItemKind kind, Guid itemId, Guid? exceptCancellationId, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var kindName = kind.ToString();
        var other = await db.PayrollCancellations.AsNoTracking().AnyAsync(
            c => c.TenantId == tenant && c.ItemKind == kindName && c.ItemId == itemId && (c.Status == "Pending" || c.Status == "Approved") && (exceptCancellationId == null || c.Id != exceptCancellationId), ct);
        if (kind == PayrollItemKind.Advance)
        {
            var a = await db.Advances.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenant && r.Id == itemId, ct);
            if (a is null)
            {
                return null;
            }

            var recoveries = await db.AdvanceRecoveries.AsNoTracking().Where(r => r.TenantId == tenant && r.AdvanceId == itemId)
                .Select(r => new { r.Amount, Open = db.PayrollRuns.Any(p => p.TenantId == r.TenantId && p.Id == r.RunId && p.PaidAt == null) }).ToListAsync(ct);
            return new CancellableItem(new EmployeeId(a.EmployeeId), a.Currency, a.Amount, Enum.Parse<DecisionStatus>(a.Status), recoveries.Sum(r => r.Amount), recoveries.Any(r => r.Open), other);
        }

        var d = await db.Deductions.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenant && r.Id == itemId, ct);
        if (d is null)
        {
            return null;
        }

        var link = await db.DeductionLinks.AsNoTracking().Where(l => l.TenantId == tenant && l.DeductionId == itemId)
            .Select(l => new { Open = db.PayrollRuns.Any(p => p.TenantId == l.TenantId && p.Id == l.RunId && p.PaidAt == null) }).SingleOrDefaultAsync(ct);
        return new CancellableItem(new EmployeeId(d.EmployeeId), d.Currency, d.Amount, Enum.Parse<DecisionStatus>(d.Status), link is null ? 0m : d.Amount, link?.Open ?? false, other);
    }

    public void Add(PayrollItemCancellation c)
    {
        var row = new PayrollCancellationRow { ItemKind = c.Kind.ToString(), ItemId = c.ItemId, EmployeeId = c.EmployeeId.Value, Currency = c.Currency, Remaining = c.Remaining };
        DecisionQuery.CopyNew(row, c);
        db.PayrollCancellations.Add(row);
    }

    public void SaveDecision(PayrollItemCancellation c) => AuditMapping.CopyDecision(c.Decision, c.DecisionAudit, _tracked[c.Id]);

    public async Task<IReadOnlyList<PayrollItemCancellation>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        return (await DecisionQuery.Page(db.PayrollCancellations, tenantId, page, (q, e) => q.Where(r => r.EmployeeId == e.Value)).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static PayrollItemCancellation ToDomain(PayrollCancellationRow r) =>
        PayrollItemCancellation.Restore(
            r.Id, new TenantId(r.TenantId), Enum.Parse<PayrollItemKind>(r.ItemKind), r.ItemId, new EmployeeId(r.EmployeeId), r.Currency, r.Remaining,
            AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}
