using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Finance.Infrastructure.Persistence;

namespace Sgt.Modules.Finance.Infrastructure;

/// <summary>Bu modülün bekleyen dört göz talepleri ortak onay kutusuna açılır (Spec 071). Tablo/izin/karar yolu sabittir; yeni talep türü = bir satır.</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("finance.cage_adjustment_requests", "Kasa düzeltme", "cage.adjustment:approve", "/api/v1/cage/adjustments/{id}/decision"),
        new("finance.crypto_purchases", "Kripto alım", "crypto.purchase:approve", "/api/v1/crypto-purchases/{id}/decision", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("finance.markers", "Marker", "marker.issue:approve", "/api/v1/markers/{id}/decision", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("finance.facility_setting_proposals", "Tesis ayarı önerisi", "settings.finance:approve", "/api/v1/settings/finance/proposals/{id}/decision"),
        new("finance.player_account_transactions", "İskonto", "account.discount:approve", "/api/v1/player-accounts/discounts/{id}/decision", Where: "status = 'Pending' AND kind = 'Discount'", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("finance.player_account_transactions", "Chip düzeltme", "account.chipadjust:approve", "/api/v1/player-accounts/chip-adjustments/{id}/decision", Where: "status = 'Pending' AND kind = 'ChipAdjustment'", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("finance.vault_operations", "Ana kasa dış hareket", "vault.external:approve", "/api/v1/vault/external/{id}/decision", Where: "status = 'Pending' AND kind IN ('ExternalIn','ExternalOut')", LabelColumn: "kind"),
        new("finance.vault_operations", "Ana kasa transfer", "vault.transfer:approve", "/api/v1/vault/transfers/{id}/decision", Where: "status = 'Pending' AND kind IN ('DrawerIssue','DrawerReturn')", LabelColumn: "kind"),
        new("finance.vault_operations", "Ana kasa sayım", "vault.count:approve", "/api/v1/vault/counts/{id}/decision", Where: "status = 'Pending' AND kind = 'Count'", LabelColumn: "kind"),
        new("finance.vault_operations", "Masa fill/credit", "live.chips:approve", "/api/v1/table-ops/movements/{id}/decision", Where: "status = 'Pending' AND kind IN ('TableFill','TableCredit')", LabelColumn: "kind"),
        new("finance.vault_operations", "Masa drop", "live.drop:approve", "/api/v1/table-ops/drops/{id}/decision", Where: "status = 'Pending' AND kind IN ('TableDrop','TableDropCorrection')", LabelColumn: "kind"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Finance", sp.GetRequiredService<FinanceDbContext>(), Tables));
}
