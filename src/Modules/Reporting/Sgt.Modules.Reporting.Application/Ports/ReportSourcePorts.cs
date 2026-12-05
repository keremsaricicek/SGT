using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Modules.Reporting.Application.Ports;

/// <summary>Oyuncu değeri satırı (Spec 045 KK6). Kişisel veri yok: yalnız oyuncu numarası.</summary>
public sealed record PlayerValueRow(
    string PlayerNumber, string Currency, decimal AverageDailyTheo, decimal TotalWager, decimal WinLoss, decimal CompGiven, long LoyaltyPoints);

/// <summary>
/// Host/PR satırı (Spec 045 KK6): host adı, portföy ve sonuç toplamları. Collections = marker geri ödemesi (tahsilat).
/// Players: host'a atanan oyuncu sayısı; Visits: portföydeki oyuncuların oynadığı gün sayıları toplamı.
/// </summary>
public sealed record HostActivityRow(string HostName, string Currency, int Players, int Visits, decimal TheoreticalWin, decimal CompGiven, decimal Collections);

/// <summary>
/// Kaynak portları: ilgili modülün Contracts sorgusu yayımlanınca Infrastructure'da adaptör yazılır. Bağlı kaynak yoksa null döner ("veri yok").
/// </summary>
public interface IPlayerValueSource
{
    Task<IReadOnlyList<PlayerValueRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct);
}

public interface IHostActivitySource
{
    Task<IReadOnlyList<HostActivityRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct);
}

public enum ReconciliationArea
{
    Cage,
    Drop,
    Accounting,
    FoodBeverage,
    Folio,
}

public sealed record ReconciliationFigure(string Currency, decimal Amount);

/// <summary>Bir alanın bir iş günü için para birimi bazında tutarı; kaynak yoksa null.</summary>
public interface IReconciliationSource
{
    ReconciliationArea Area { get; }

    Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct);
}

/// <summary>
/// F&B satır (Spec 046 KK1). Satır türleri: ürün satışı (Quantity, SalesAmount), comp ödemesi toplamı (CompAmount; ürün kırılımı yok),
/// stok bakiyesi (StockQuantity, dönem sonu). Maliyet bilgisi olmadığından stok değeri değil miktar verilir.
/// </summary>
public sealed record FbReportRow(string Product, string Currency, decimal Quantity, decimal SalesAmount, decimal CompAmount, decimal StockQuantity);

/// <summary>Muhasebe özet satırı (Spec 046 KK2): bölüm (Mizan/Gelir/Departman), kalem ve tutarlar.</summary>
public sealed record AccountingReportRow(string Section, string Item, string Currency, decimal Debit, decimal Credit, decimal Balance);

/// <summary>İK özet satırı (Spec 046 KK3): departman toplamları; kişi bilgisi içermez.</summary>
public sealed record HrReportRow(string Department, int Headcount, int AttendanceDays, decimal OvertimeHours, string Currency, decimal PayrollTotal);

public interface IFbReportSource
{
    Task<IReadOnlyList<FbReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct);
}

public interface IAccountingReportSource
{
    Task<IReadOnlyList<AccountingReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct);
}

public interface IHrReportSource
{
    Task<IReadOnlyList<HrReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct);
}
