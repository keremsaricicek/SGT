using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Accounting.Infrastructure.Persistence;

namespace Sgt.Modules.Accounting.Infrastructure;

/// <summary>Bu modülün bekleyen dört göz talepleri ortak onay kutusuna açılır (Spec 080). Tablo/izin/karar yolu sabittir; yeni talep türü = bir satır.</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("accounting.reversal_requests", "Muhasebe ters kaydı", "accounting.reversal:approve", "/api/v1/accounting/reversals/{id}/decision", RequesterColumn: "actor_id"),
        new("accounting.mapping_proposals", "Hesap eşleme önerisi", "accounting.mapping:approve", "/api/v1/accounting/mappings/proposals/{id}/decision", RequesterColumn: "actor_id", LabelColumn: "source_key"),
        new("accounting.period_reopenings", "Dönem yeniden açma", "accounting.period:reopen_approve", "/api/v1/accounting/period-reopenings/{id}/decision", RequesterColumn: "actor_id"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Accounting", sp.GetRequiredService<AccountingDbContext>(), Tables));
}
