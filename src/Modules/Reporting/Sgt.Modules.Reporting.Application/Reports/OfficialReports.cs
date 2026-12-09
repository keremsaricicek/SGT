using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Reporting.Application.Ports;
using static Sgt.Modules.Reporting.Application.Reports.ReportFormat;

namespace Sgt.Modules.Reporting.Application.Reports;

/// <summary>
/// Eşik üstü nakit işlem bildirimi (Spec 081 KK2): ayar KAPALIysa boş; açıksa onaylı nakit giriş/çıkış işlemlerinden eşiğe eşit veya üstü olanlar.
/// Kişisel veri yok: yalnız oyuncu numarası. En çok <see cref="MaxRows"/> satır (93 günlük aralıkta; aşılırsa aralık daraltılmalıdır).
/// </summary>
public sealed class CashThresholdReport(IOfficialSettingsRepository settings, ICashTransactionQuery cash, IPlayerReportQuery players) : IReportDefinition
{
    public const int MaxRows = 5000;

    public string Code => "cash-threshold";

    public string Permission => "report.official:view";

    public string Title => "Eşik üstü nakit işlem bildirimi";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("at", "Zaman (yerel)"), new("player", "Oyuncu no"), new("direction", "Yön"), new("currency", "Para birimi"), new("amount", "Tutar", true), new("threshold", "Eşik", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var s = await settings.Active(tenantId, ct);
        if (!s.Enabled || s.Thresholds.Count == 0)
        {
            return new ReportData([]);
        }

        var rows = await cash.AtOrAbove(tenantId, range.FromInstant, range.ToInstant, s.Thresholds.Select(t => new CashThreshold(t.Key, t.Value)).ToList(), MaxRows, ct);
        var numbers = rows.Count == 0 ? new Dictionary<Guid, string>() : await players.PlayerNumbers(tenantId, rows.Select(r => r.PlayerId).Distinct().ToList(), ct);
        return new ReportData(rows.Select(r => (IReadOnlyList<string>)[
            TimeZoneInfo.ConvertTime(r.At, BusinessCalendar.TimeZone).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            numbers.GetValueOrDefault(r.PlayerId) ?? "-", r.IsCashIn ? "Giriş" : "Çıkış", r.Currency, Num(r.Amount), Num(s.Thresholds[r.Currency])]).ToList());
    }
}

/// <summary>
/// Resmi nakit raporu (Spec 081 KK3): iş günü ve para birimi bazında nakit giriş/çıkış, eşik üstü işlem sayısı, vergi tabanı (= nakit giriş) ve vergi (taban × oran; oran yoksa boş).
/// Vergi tabanı tanımı kurallar gelince güncellenir; ayar kapalıyken rapor boştur.
/// </summary>
public sealed class OfficialCashReport(IOfficialSettingsRepository settings, ICashTransactionQuery cash) : IReportDefinition
{
    public string Code => "official-cash";

    public string Permission => "report.official:view";

    public string Title => "Resmi nakit raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Tarih"), new("currency", "Para birimi"), new("cashIn", "Nakit giriş", true), new("cashOut", "Nakit çıkış", true), new("transactions", "İşlem", true),
        new("overThreshold", "Eşik üstü işlem", true), new("taxBase", "Vergi tabanı", true), new("tax", "Vergi", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var s = await settings.Active(tenantId, ct);
        if (!s.Enabled)
        {
            return new ReportData([]);
        }

        var totals = await cash.DailyTotals(tenantId, range.FromInstant, range.ToInstant, ct);
        var over = s.Thresholds.Count == 0
            ? []
            : await cash.AtOrAbove(tenantId, range.FromInstant, range.ToInstant, s.Thresholds.Select(t => new CashThreshold(t.Key, t.Value)).ToList(), CashThresholdReport.MaxRows, ct);
        var overCount = over.GroupBy(o => (Day: DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(o.At, BusinessCalendar.TimeZone).DateTime), o.Currency)).ToDictionary(g => g.Key, g => g.Count());
        return new ReportData(totals.Select(t =>
        {
            var tax = s.TaxPercent is { } p ? Num(decimal.Round(t.CashIn * p / 100m, 2, MidpointRounding.AwayFromZero)) : string.Empty;
            return (IReadOnlyList<string>)[Day(t.Day), t.Currency, Num(t.CashIn), Num(t.CashOut), Num(t.Transactions), Num(overCount.GetValueOrDefault((t.Day, t.Currency))), Num(t.CashIn), tax];
        }).ToList());
    }
}
