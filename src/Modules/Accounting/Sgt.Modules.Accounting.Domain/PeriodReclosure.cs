using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

/// <summary>
/// Yeniden açılmış dönemin tekrar kapatılması (Spec 052 KK6). Her yeniden açma en çok bir kez kapatılır; Generation dönemin kaçıncı kapanışı olduğunu gösterir
/// (ilk kilit 0, ilk yeniden kapatma 1...). Kapanışta bakiye özeti bu nesil için yeniden üretilir; raporlar en son nesli okur. Append-only.
/// </summary>
public sealed record PeriodReclosure(Guid Id, TenantId TenantId, int Year, int Month, Guid ReopeningId, int Generation, AuditContext Audit, DateTimeOffset At)
{
    public bool IsSameRequest(int year, int month) => Year == year && Month == month;
}
