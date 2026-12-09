using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Contracts;

/// <summary>
/// Departman özeti (kişi bilgisi yok). Headcount: aralık sonunda aktif personel; AttendanceDays: giriş kaydı olan (personel, gün) sayısı;
/// OvertimeMinutes: onaylı fazla mesai; PayrollNet: aralığın aylarındaki onaylı/ödenmiş bordroların net toplamı (para birimi bazında).
/// Departman = aralık sonunda geçerli son sözleşmenin departmanı.
/// </summary>
public sealed record HrDepartmentTotals(string Department, int Headcount, int AttendanceDays, int OvertimeMinutes, string Currency, decimal PayrollNet);

public interface IHrReportQuery
{
    Task<IReadOnlyList<HrDepartmentTotals>> ForRange(TenantId tenantId, DateOnly from, DateOnly to, CancellationToken ct);
}
