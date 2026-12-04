using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Modules.Reporting.Application.Ports;

/// <summary>Oyuncu değeri satırı (Spec 045 KK6). Kişisel veri yok: yalnız oyuncu numarası.</summary>
public sealed record PlayerValueRow(
    string PlayerNumber, string Currency, decimal AverageDailyTheo, decimal TotalWager, decimal WinLoss, decimal CompGiven, long LoyaltyPoints);

/// <summary>Host/PR satırı (Spec 045 KK6): host adı, portföy ve sonuç toplamları.</summary>
public sealed record HostActivityRow(string HostName, string Currency, int Players, int Visits, decimal TheoreticalWin, decimal CompGiven);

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
