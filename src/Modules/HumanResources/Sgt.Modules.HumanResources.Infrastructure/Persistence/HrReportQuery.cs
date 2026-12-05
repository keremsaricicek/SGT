using System.Data;
using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

/// <summary>
/// Rapor kaynağı (salt okuma): departman bazında kadro, devam, fazla mesai ve bordro net toplamı. Tenant kapsamlı, tarih aralıklı,
/// kişi başına toplamlar SQL'de hesaplanır (tek sorgu/ölçü), departman eşlemesi bellekte tek sözleşme listesiyle yapılır; kişi bilgisi döndürülmez.
/// Tek RepeatableRead işlem. Para birimi satırları: ilk satır kadro/devam/mesai taşır, sonrakiler yalnız bordro (çift sayım olmaz).
/// </summary>
internal sealed class HrReportQuery(HrDbContext db) : IHrReportQuery
{
    private const string NoCurrency = "-";

    public async Task<IReadOnlyList<HrDepartmentTotals>> ForRange(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var tenant = tenantId.Value;
        var fromInstant = BusinessDay.For(from).Start;
        var toInstant = BusinessDay.For(to).End;
        var inDirection = nameof(AttendanceDirection.In);
        var approved = nameof(DecisionStatus.Approved);
        var (fromPeriod, toPeriod) = ((from.Year * 100) + from.Month, (to.Year * 100) + to.Month);

        await using var consistent = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var headcount = await db.Employees.AsNoTracking()
            .Where(e => e.TenantId == tenant && e.HireDate <= to && (e.TerminationDate == null || e.TerminationDate > to))
            .Select(e => e.Id).ToListAsync(ct);
        var contracts = await db.Contracts.AsNoTracking()
            .Where(c => c.TenantId == tenant && c.StartDate <= to)
            .Select(c => new { c.EmployeeId, c.Department, c.StartDate }).ToListAsync(ct);
        var attendance = await db.Database.SqlQuery<AttendanceDays>($"""
            SELECT employee_id, COUNT(DISTINCT (at AT TIME ZONE 'Asia/Famagusta')::date)::int AS days
            FROM hr.attendance_records
            WHERE tenant_id = {tenant} AND direction = {inDirection} AND at >= {fromInstant.ToUniversalTime()} AND at < {toInstant.ToUniversalTime()}
            GROUP BY employee_id
            """).ToListAsync(ct);
        var overtime = await db.Overtime.AsNoTracking()
            .Where(o => o.TenantId == tenant && o.Status == approved && o.WorkDate >= from && o.WorkDate <= to)
            .GroupBy(o => o.EmployeeId)
            .Select(g => new { EmployeeId = g.Key, Minutes = g.Sum(o => o.Minutes) })
            .ToListAsync(ct);
        var payroll = await db.PayrollRuns.AsNoTracking()
            .Where(r => r.TenantId == tenant && r.Status == approved && (r.Year * 100) + r.Month >= fromPeriod && (r.Year * 100) + r.Month <= toPeriod)
            .Join(db.PayrollLines.AsNoTracking(), r => new { r.TenantId, RunId = r.Id }, l => new { l.TenantId, l.RunId }, (r, l) => l)
            .GroupBy(l => new { l.EmployeeId, l.Currency })
            .Select(g => new { g.Key.EmployeeId, g.Key.Currency, Net = g.Sum(l => l.Net) })
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);

        var departmentOf = contracts.GroupBy(c => c.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.StartDate).First().Department);
        string Department(Guid employee) => departmentOf.GetValueOrDefault(employee) ?? "(sözleşmesiz)";

        var departments = headcount.Select(Department)
            .Concat(attendance.Select(a => Department(a.EmployeeId))).Concat(overtime.Select(o => Department(o.EmployeeId)))
            .Concat(payroll.Select(p => Department(p.EmployeeId)))
            .Distinct().Order(StringComparer.Ordinal).ToList();

        var rows = new List<HrDepartmentTotals>();
        foreach (var department in departments)
        {
            var count = headcount.Count(e => Department(e) == department);
            var days = attendance.Where(a => Department(a.EmployeeId) == department).Sum(a => a.Days);
            var minutes = overtime.Where(o => Department(o.EmployeeId) == department).Sum(o => o.Minutes);
            var pay = payroll.Where(p => Department(p.EmployeeId) == department).GroupBy(p => p.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            if (pay.Count == 0)
            {
                rows.Add(new HrDepartmentTotals(department, count, days, minutes, NoCurrency, 0m));
                continue;
            }

            rows.AddRange(pay.Select((g, i) => new HrDepartmentTotals(department, i == 0 ? count : 0, i == 0 ? days : 0, i == 0 ? minutes : 0, g.Key, g.Sum(p => p.Net))));
        }

        return rows;
    }

    internal sealed record AttendanceDays(Guid EmployeeId, int Days);
}
