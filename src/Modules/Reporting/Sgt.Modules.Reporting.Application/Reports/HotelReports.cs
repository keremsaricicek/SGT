using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Contracts;
using static Sgt.Modules.Reporting.Application.Reports.ReportFormat;

namespace Sgt.Modules.Reporting.Application.Reports;

/// <summary>Otel raporları (Spec 070): Hotel Contracts salt-okuma sorgusundan; kişisel veri yok (rezervasyon no, oda tipi/numarası).</summary>
internal static class HotelReportRows
{
    public static IReadOnlyList<string> Movement(HotelMovementRow r) =>
        [Day(r.Date), r.ReservationNo, r.RoomType, r.RoomNumber ?? string.Empty, r.Status, Num(r.Nights), Num(r.Adults), r.Source];

    public static readonly IReadOnlyList<ReportColumn> MovementColumns =
    [
        new("date", "Tarih"), new("reservation", "Rezervasyon no"), new("roomType", "Oda tipi"), new("room", "Oda"), new("status", "Durum"),
        new("nights", "Gece", true), new("adults", "Kişi", true), new("source", "Kaynak"),
    ];
}

/// <summary>Varış raporu: giriş günü aralıkta olan, iptal/red olmayan rezervasyonlar.</summary>
public sealed class HotelArrivalsReport(IHotelReportQuery query) : IReportDefinition
{
    public string Code => "hotel-arrivals";

    public string Permission => "report.hotel:view";

    public string Title => "Otel varış raporu";

    public IReadOnlyList<ReportColumn> Columns => HotelReportRows.MovementColumns;

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        return new ReportData((await query.Arrivals(tenantId, range.From, range.To, ct)).Select(HotelReportRows.Movement).ToList());
    }
}

/// <summary>Ayrılış raporu: çıkış yapmış/yapacak konaklamalar (gerçekleşen çıkışta gerçek gün).</summary>
public sealed class HotelDeparturesReport(IHotelReportQuery query) : IReportDefinition
{
    public string Code => "hotel-departures";

    public string Permission => "report.hotel:view";

    public string Title => "Otel ayrılış raporu";

    public IReadOnlyList<ReportColumn> Columns => HotelReportRows.MovementColumns;

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        return new ReportData((await query.Departures(tenantId, range.From, range.To, ct)).Select(HotelReportRows.Movement).ToList());
    }
}

/// <summary>Günlük doluluk: oda sayısı güncel satılabilir oda adedidir (geçmiş günler için de bugünkü envanter).</summary>
public sealed class HotelOccupancyReport(IHotelReportQuery query) : IReportDefinition
{
    public string Code => "hotel-occupancy";

    public string Permission => "report.hotel:view";

    public string Title => "Otel doluluk raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Tarih"), new("rooms", "Satılabilir oda", true), new("occupied", "Dolu oda", true), new("occupancy", "Doluluk %", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = await query.Occupancy(tenantId, range.From, range.To, ct);
        return new ReportData(rows.Select(r => (IReadOnlyList<string>)[Day(r.Date), Num(r.Rooms), Num(r.Occupied), Percent(r.Occupied, r.Rooms)]).ToList());
    }
}

/// <summary>Günlük gelir: iş günü, masraf türü ve para birimi bazında brüt ve içindeki vergi (düzeltmeler düşülmüş; ödeme/aktarım dahil değil).</summary>
public sealed class HotelRevenueReport(IHotelReportQuery query) : IReportDefinition
{
    public string Code => "hotel-revenue";

    public string Permission => "report.hotel:view";

    public string Title => "Otel gelir raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Tarih"), new("kind", "Tür"), new("currency", "Para birimi"), new("gross", "Brüt", true), new("tax", "Vergi", true), new("net", "Net", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = await query.Revenue(tenantId, range.From, range.To, ct);
        return new ReportData(rows.Select(r => (IReadOnlyList<string>)[Day(r.Date), r.Kind, r.Currency, Num(r.Gross), Num(r.Tax), Num(r.Gross - r.Tax)]).ToList());
    }
}

/// <summary>Gün sonu (gece denetimi) kayıtları: kapanan iş günleri.</summary>
public sealed class HotelDayEndReport(IHotelReportQuery query) : IReportDefinition
{
    public string Code => "hotel-day-end";

    public string Permission => "report.hotel:view";

    public string Title => "Otel gün sonu raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "İş günü"), new("stays", "İşlenen konaklama", true), new("nights", "Yazılan gece", true), new("noShows", "No-show", true), new("closedAt", "Kapanış (UTC)"),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = await query.DayEnds(tenantId, range.From, range.To, ct);
        return new ReportData(rows.Select(r => (IReadOnlyList<string>)[Day(r.BusinessDate), Num(r.StaysProcessed), Num(r.NightsPosted), Num(r.NoShows), r.ClosedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)]).ToList());
    }
}

/// <summary>
/// Gelir yönetimi göstergeleri (Spec 083): gün ve para birimi bazında doluluk, ADR ve RevPAR. Oda geliri = RoomCharge net (vergi hariç, düzeltmeler düşülmüş);
/// ADR = oda geliri / dolu oda; RevPAR = oda geliri / satılabilir oda. Sıfıra bölme boş bırakılır, yuvarlama 2 hane (sıfırdan uzağa).
/// </summary>
public sealed class HotelRevenueManagementReport(IHotelReportQuery query) : IReportDefinition
{
    private const string RoomChargeKind = "RoomCharge";

    public string Code => "hotel-revenue-mgmt";

    public string Permission => "report.hotel:view";

    public string Title => "Otel gelir yönetimi (doluluk, ADR, RevPAR)";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("date", "Tarih"), new("currency", "Para birimi"), new("rooms", "Satılabilir oda", true), new("occupied", "Dolu oda", true), new("occupancy", "Doluluk %", true),
        new("roomRevenue", "Oda geliri (net)", true), new("adr", "ADR", true), new("revpar", "RevPAR", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var occupancy = await query.Occupancy(tenantId, range.From, range.To, ct);
        var revenue = (await query.Revenue(tenantId, range.From, range.To, ct)).Where(r => r.Kind == RoomChargeKind).ToList();
        var currencies = revenue.Select(r => r.Currency).Distinct().Order(StringComparer.Ordinal).ToList();
        if (currencies.Count == 0)
        {
            currencies.Add("-");
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var day in occupancy.OrderBy(o => o.Date))
        {
            foreach (var currency in currencies)
            {
                var net = revenue.Where(r => r.Date == day.Date && r.Currency == currency).Sum(r => r.Gross - r.Tax);
                rows.Add([Day(day.Date), currency, Num(day.Rooms), Num(day.Occupied), Percent(day.Occupied, day.Rooms), Num(Round(net)), Ratio(net, day.Occupied), Ratio(net, day.Rooms)]);
            }
        }

        return new ReportData(rows);
    }

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static string Ratio(decimal amount, decimal divisor) => divisor == 0 ? string.Empty : Num(Round(amount / divisor));
}

/// <summary>Pickup: rezervasyonun oluşturulduğu iş günü ve para birimi bazında alınan rezervasyon, oda gecesi ve rezerve oda geliri (iptal/red hariç).</summary>
public sealed class HotelPickupReport(IHotelReportQuery query) : IReportDefinition
{
    public string Code => "hotel-pickup";

    public string Permission => "report.hotel:view";

    public string Title => "Otel pickup raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("bookingDate", "Rezervasyon günü"), new("currency", "Para birimi"), new("reservations", "Rezervasyon", true), new("roomNights", "Oda gecesi", true),
        new("revenue", "Rezerve oda geliri", true), new("avgRate", "Ort. gecelik", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(range);
        var rows = await query.Pickup(tenantId, range.From, range.To, ct);
        return new ReportData(rows.Select(r => (IReadOnlyList<string>)[
            Day(r.BookingDate), r.Currency, Num(r.Reservations), Num(r.RoomNights), Num(HotelRevenueManagementReport.Round(r.Revenue)), HotelRevenueManagementReport.Ratio(r.Revenue, r.RoomNights)]).ToList());
    }
}
