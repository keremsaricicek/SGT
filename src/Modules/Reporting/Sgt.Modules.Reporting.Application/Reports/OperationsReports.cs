using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using static Sgt.Modules.Reporting.Application.Reports.ReportFormat;

namespace Sgt.Modules.Reporting.Application.Reports;

/// <summary>F&B ürün satışı, comp ödemesi ve dönem sonu stok miktarı (Spec 046 KK1). Maliyet verisi olmadığından stok değeri yoktur.</summary>
public sealed class FbReport(IFbReportSource source) : IReportDefinition
{
    public string Code => "fnb";

    public string Permission => "report.fnb:view";

    public string Title => "F&B satış ve stok raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("product", "Ürün"), new("currency", "Para birimi"), new("quantity", "Adet", true), new("sales", "Satış", true),
        new("compAmount", "Comp tutarı", true), new("stockQuantity", "Stok miktarı (dönem sonu)", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        var rows = await source.Rows(tenantId, range, ct);
        return rows is null
            ? ReportData.NoData
            : new ReportData(rows
                .OrderBy(r => r.Product, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
                .Select(r => (IReadOnlyList<string>)[r.Product, r.Currency, Num(r.Quantity), Num(r.SalesAmount), Num(r.CompAmount), Num(r.StockQuantity)])
                .ToList());
    }
}

/// <summary>Mizan özeti, gelir tablosu ve departman kârlılığı satırları (Spec 046 KK2).</summary>
public sealed class AccountingSummaryReport(IAccountingReportSource source) : IReportDefinition
{
    public string Code => "accounting";

    public string Permission => "report.accounting:view";

    public string Title => "Muhasebe özet raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("section", "Bölüm"), new("item", "Kalem"), new("currency", "Para birimi"), new("debit", "Borç", true), new("credit", "Alacak", true), new("balance", "Bakiye", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        var rows = await source.Rows(tenantId, range, ct);
        return rows is null
            ? ReportData.NoData
            : new ReportData(rows
                .OrderBy(r => r.Section, StringComparer.Ordinal).ThenBy(r => r.Item, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
                .Select(r => (IReadOnlyList<string>)[r.Section, r.Item, r.Currency, Num(r.Debit), Num(r.Credit), Num(r.Balance)])
                .ToList());
    }
}

/// <summary>Departman bazında kadro, devam, fazla mesai, bordro toplamı (Spec 046 KK3). Kişi adı/kimlik yok.</summary>
public sealed class HrSummaryReport(IHrReportSource source) : IReportDefinition
{
    public string Code => "hr";

    public string Permission => "report.hr:view";

    public string Title => "İK özet raporu";

    public IReadOnlyList<ReportColumn> Columns { get; } =
    [
        new("department", "Departman"), new("headcount", "Kadro", true), new("attendanceDays", "Devam (gün)", true), new("overtimeHours", "Fazla mesai (saat)", true),
        new("currency", "Para birimi"), new("payroll", "Bordro toplamı", true),
    ];

    public async Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct)
    {
        var rows = await source.Rows(tenantId, range, ct);
        return rows is null
            ? ReportData.NoData
            : new ReportData(rows
                .OrderBy(r => r.Department, StringComparer.Ordinal).ThenBy(r => r.Currency, StringComparer.Ordinal)
                .Select(r => (IReadOnlyList<string>)[r.Department, Num(r.Headcount), Num(r.AttendanceDays), Num(r.OvertimeHours), r.Currency, Num(r.PayrollTotal)])
                .ToList());
    }
}
