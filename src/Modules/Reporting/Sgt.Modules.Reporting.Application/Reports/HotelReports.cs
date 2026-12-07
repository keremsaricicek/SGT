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
