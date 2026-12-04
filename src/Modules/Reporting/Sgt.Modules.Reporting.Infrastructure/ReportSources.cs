using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;

namespace Sgt.Modules.Reporting.Infrastructure;

/// <summary>
/// Kaynak adaptörleri. Contracts sorgusu henüz yayımlanmamış alanlar "veri yok" döner (null); sorgu yayımlanınca
/// ilgili sınıf gerçek adaptörle değiştirilir (Spec 045 KK6-KK7).
/// </summary>
internal sealed class UnavailablePlayerValueSource : IPlayerValueSource
{
    public Task<IReadOnlyList<PlayerValueRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult<IReadOnlyList<PlayerValueRow>?>(null);
}

internal sealed class UnavailableHostActivitySource : IHostActivitySource
{
    public Task<IReadOnlyList<HostActivityRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult<IReadOnlyList<HostActivityRow>?>(null);
}

internal sealed class UnavailableReconciliationSource(ReconciliationArea area) : IReconciliationSource
{
    public ReconciliationArea Area => area;

    public Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct) => Task.FromResult<IReadOnlyList<ReconciliationFigure>?>(null);
}

/// <summary>Kasa tarafı: Finance Contracts günlük özetinden net çip akışı (satış − bozdurma).</summary>
internal sealed class CageReconciliationSource(IDailyCageQuery cage) : IReconciliationSource
{
    public ReconciliationArea Area => ReconciliationArea.Cage;

    public async Task<IReadOnlyList<ReconciliationFigure>?> Figures(TenantId tenantId, BusinessDay day, CancellationToken ct) =>
        (await cage.For(tenantId, day, ct)).Currencies.Select(c => new ReconciliationFigure(c.Currency, c.ChipSales - c.ChipRedemptions)).ToList();
}

internal sealed class UnavailableFbReportSource : IFbReportSource
{
    public Task<IReadOnlyList<FbReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult<IReadOnlyList<FbReportRow>?>(null);
}

internal sealed class UnavailableAccountingReportSource : IAccountingReportSource
{
    public Task<IReadOnlyList<AccountingReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult<IReadOnlyList<AccountingReportRow>?>(null);
}

internal sealed class UnavailableHrReportSource : IHrReportSource
{
    public Task<IReadOnlyList<HrReportRow>?> Rows(TenantId tenantId, ReportRange range, CancellationToken ct) => Task.FromResult<IReadOnlyList<HrReportRow>?>(null);
}
