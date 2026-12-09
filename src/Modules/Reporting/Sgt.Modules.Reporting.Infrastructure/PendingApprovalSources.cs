using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Reporting.Infrastructure.Persistence;

namespace Sgt.Modules.Reporting.Infrastructure;

/// <summary>Hedef/bütçe ve resmi rapor ayar önerileri ortak onay kutusuna açılır (Spec 080/081).</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("reporting.target_proposals", "Hedef/bütçe önerisi", "report.targets:approve", "/api/v1/reports/targets/proposals/{id}/decision", AmountColumn: "amount", CurrencyColumn: "currency", LabelColumn: "kind"),
        new("reporting.official_settings_proposals", "Resmi rapor ayarı", "report.official_settings:approve", "/api/v1/reports/official-settings/proposals/{id}/decision"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Reporting", sp.GetRequiredService<ReportingDbContext>(), Tables));
}
