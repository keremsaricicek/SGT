using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Reporting.Application.Live;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Panel;

/// <summary>Yönetici paneli (Spec 030 KK6). Tarih verilmezse bugün; bugünden ileri ve 92 günden eski tarih reddedilir.</summary>
public sealed record GetManagementPanelQuery(TenantId TenantId, DateOnly? Date);

/// <summary>Dönem sonucu (casino sonucu = canlı oyun + slot), para birimi bazında; hedefsiz de görünür.</summary>
public sealed record PanelActual(string Period, string Currency, decimal CasinoResult);

/// <summary>Actual: WinTarget için casino sonucu, LossBudget için zarar (negatif sonucun mutlak değeri; kâr varsa 0).</summary>
public sealed record PanelRow(string Period, string Kind, string Currency, decimal Target, decimal Actual, decimal Percent, string Status);

public sealed record PanelAlert(string AlertKind, string Period, string Currency, decimal Target, decimal Actual);

public sealed record ManagementPanel(
    DateOnly Date, DateOnly WeekStart, DateTimeOffset UpdatedAt, bool IsStale,
    IReadOnlyList<PanelActual> Actuals, IReadOnlyList<PanelRow> Rows, IReadOnlyList<PanelAlert> Alerts);

public sealed class GetManagementPanelHandler(
    IDailyFloorQuery dailyFloor, IDailyCageQuery dailyCage, ITargetRepository targets, ReportCache cache, IClock clock)
    : IQueryHandler<GetManagementPanelQuery, Result<ManagementPanel>>
{
    public const int MaxDaysBack = 92;
    public static readonly TimeSpan TodayTtl = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan PastTtl = TimeSpan.FromMinutes(10);

    public async Task<Result<ManagementPanel>> Handle(GetManagementPanelQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var today = clock.LocalToday();
        var date = query.Date ?? today;
        if (date > today || date < today.AddDays(-MaxDaysBack))
        {
            return ReportingErrors.DateOutOfRange;
        }

        var weekStart = date.AddDays(-(((int)date.DayOfWeek + 6) % 7)); // Pazartesi
        var daily = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var weekly = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var updatedAt = DateTimeOffset.MaxValue;
        var stale = false;
        for (var d = weekStart; d <= date; d = d.AddDays(1))
        {
            var day = d;
            var cached = await cache.GetOrCompute($"panel:{query.TenantId.Value:N}:{d:yyyy-MM-dd}", d == today ? TodayTtl : PastTtl, c => Figures(query.TenantId, day, c), ct);
            updatedAt = cached.UpdatedAt < updatedAt ? cached.UpdatedAt : updatedAt;
            stale |= cached.IsFallback;
            foreach (var f in cached.Value)
            {
                weekly[f.Currency] = weekly.GetValueOrDefault(f.Currency) + f.Live + f.Slot;
                if (d == date)
                {
                    daily[f.Currency] = f.Live + f.Slot;
                }
            }
        }

        var active = await targets.Active(query.TenantId, ct);
        var rows = active
            .OrderBy(t => t.Period).ThenBy(t => t.Kind).ThenBy(t => t.Currency, StringComparer.Ordinal)
            .Select(t => Row(t, (t.Period == TargetPeriod.Daily ? daily : weekly).GetValueOrDefault(t.Currency)))
            .ToList();
        var alerts = rows
            .Where(r => r.Status is "Reached" or "Exceeded")
            .Select(r => new PanelAlert(r.Status == "Reached" ? "WinTargetReached" : "LossBudgetExceeded", r.Period, r.Currency, r.Target, r.Actual))
            .ToList();
        var actuals = daily.Select(p => new PanelActual(nameof(TargetPeriod.Daily), p.Key, p.Value))
            .Concat(weekly.Select(p => new PanelActual(nameof(TargetPeriod.Weekly), p.Key, p.Value)))
            .OrderBy(a => a.Period, StringComparer.Ordinal).ThenBy(a => a.Currency, StringComparer.Ordinal)
            .ToList();
        return new ManagementPanel(date, weekStart, updatedAt, stale, actuals, rows, alerts);
    }

    private static PanelRow Row(ActiveTarget t, decimal result)
    {
        var win = t.Kind == TargetKind.WinTarget;
        var actual = win ? result : Math.Max(0m, -result);
        var status = win ? (actual >= t.Amount ? "Reached" : "Behind") : (actual > t.Amount ? "Exceeded" : "WithinBudget");
        return new PanelRow(t.Period.ToString(), t.Kind.ToString(), t.Currency, t.Amount, actual, decimal.Round(actual * 100m / t.Amount, 1), status);
    }

    private async Task<IReadOnlyList<DayFigures.Figure>> Figures(TenantId tenantId, DateOnly date, CancellationToken ct)
    {
        var day = BusinessDay.For(date);
        var floor = await dailyFloor.For(tenantId, day, ct);
        var cage = await dailyCage.For(tenantId, day, ct);
        return DayFigures.ByCurrency(floor, cage);
    }
}
