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
/// Gizlilik (denetim F4): bordroya yalnız ÖDENMİŞ koşular girer; bordrosu olan personel sayısı k'dan (<see cref="HrReportOptions.MinGroupSize"/>) az olan bölümün
/// net toplamı kişisel maaşı sızdırmasın diye "(Diğer)" satırında birleştirilir; birleşik grup da k'dan azsa net toplam hiç verilmez (0).
/// </summary>
internal sealed class HrReportQuery(HrDbContext db, HrReportOptions options) : IHrReportQuery
{
    private const string NoCurrency = "-";
    internal const string OtherDepartment = "(Diğer)";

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
            .Where(r => r.TenantId == tenant && r.Status == approved && r.PaidAt != null && (r.Year * 100) + r.Month >= fromPeriod && (r.Year * 100) + r.Month <= toPeriod)
            .Join(db.PayrollLines.AsNoTracking(), r => new { r.TenantId, RunId = r.Id }, l => new { l.TenantId, l.RunId }, (r, l) => l)
            .GroupBy(l => new { l.EmployeeId, l.Currency })
            .Select(g => new { g.Key.EmployeeId, g.Key.Currency, Net = g.Sum(l => l.Net) })
            .ToListAsync(ct);
        await consistent.CommitAsync(ct);

        var departmentOf = contracts.GroupBy(c => c.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.StartDate).First().Department);
        string Department(Guid employee) => departmentOf.GetValueOrDefault(employee) ?? "(sözleşmesiz)";

        // Bordro gizliliği: bölümün bordrolu (ödenmiş) personel sayısı k'dan azsa o personelin neti "(Diğer)"e taşınır; o grup da k'dan azsa atılır.
        var payrollPeople = payroll.Select(p => p.EmployeeId).Distinct().ToList();
        var smallDepartments = payrollPeople.GroupBy(Department).Where(g => g.Count() < options.MinGroupSize).Select(g => g.Key).ToHashSet();
        var mergedPeople = payrollPeople.Where(e => smallDepartments.Contains(Department(e))).Count();
        var hideMerged = mergedPeople < options.MinGroupSize;
        string PayDepartment(Guid employee) => smallDepartments.Contains(Department(employee)) ? OtherDepartment : Department(employee);
        payroll = payroll.Where(p => !hideMerged || !smallDepartments.Contains(Department(p.EmployeeId))).ToList();

        var departments = headcount.Select(Department)
            .Concat(attendance.Select(a => Department(a.EmployeeId))).Concat(overtime.Select(o => Department(o.EmployeeId)))
            .Concat(payroll.Select(p => PayDepartment(p.EmployeeId)))
            .Distinct().Order(StringComparer.Ordinal).ToList();

        var rows = new List<HrDepartmentTotals>();
        foreach (var department in departments)
        {
            var count = headcount.Count(e => Department(e) == department);
            var days = attendance.Where(a => Department(a.EmployeeId) == department).Sum(a => a.Days);
            var minutes = overtime.Where(o => Department(o.EmployeeId) == department).Sum(o => o.Minutes);
            var pay = payroll.Where(p => PayDepartment(p.EmployeeId) == department).GroupBy(p => p.Currency).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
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

/// <summary>İK raporu gizlilik ayarı: bordro net toplamı en az bu kadar kişilik grupta verilir (varsayılan 5; Program: HumanResources:Report:MinGroupSize).</summary>
public sealed record HrReportOptions(int MinGroupSize = 5)
{
    public const int DefaultMinGroupSize = 5;

}
