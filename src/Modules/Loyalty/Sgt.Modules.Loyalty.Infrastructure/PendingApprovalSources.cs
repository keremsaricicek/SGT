using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Loyalty.Infrastructure.Persistence;

namespace Sgt.Modules.Loyalty.Infrastructure;

/// <summary>Bu modülün bekleyen dört göz talepleri ortak onay kutusuna açılır (Spec 080). Tablo/izin/karar yolu sabittir; yeni talep türü = bir satır.</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("loyalty.adjustment_requests", "Puan düzeltmesi", "loyalty.points:approve", "/api/v1/loyalty/adjustments/{id}/decision", LabelColumn: "points"),
        new("loyalty.comp_requests", "Puanla comp", "loyalty.comp:approve", "/api/v1/loyalty/comps/{id}/decision", LabelColumn: "points"),
        new("loyalty.rule_proposals", "Puan kuralı önerisi", "loyalty.rules:approve", "/api/v1/loyalty/rules/proposals/{id}/decision"),
        new("loyalty.comp_policy_proposals", "Comp politikası önerisi", "loyalty.comp:policy_approve", "/api/v1/loyalty/comp-policy/proposals/{id}/decision"),
        new("loyalty.direct_comps", "Doğrudan comp", "loyalty.comp:approve", "/api/v1/loyalty/direct-comps/{id}/decision", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("loyalty.promotions", "Promosyon onayı", "loyalty.promotions:approve", "/api/v1/loyalty/promotions/{id}/decision", Where: "approval_status = 'Pending'", RequesterColumn: "defined_by", RequestedAtColumn: "created_at", AmountColumn: "amount", CurrencyColumn: "currency", LabelColumn: "code"),
        new("loyalty.coupons", "Kupon onayı", "loyalty.promotions:approve", "/api/v1/loyalty/coupons/{id}/decide", Where: "status = 'PendingApproval'", RequesterColumn: "issued_by", RequestedAtColumn: "issued_at", AmountColumn: "amount", CurrencyColumn: "currency", LabelColumn: "code"),
        new("loyalty.tournaments", "Turnuva bitişi (ödül)", "loyalty.tournaments:approve_prizes", "/api/v1/loyalty/tournaments/{id}/finish-decision", Where: "status = 'FinishPending'", RequesterColumn: "finish_requested_by", RequestedAtColumn: "created_at", AmountColumn: "entry_fee", CurrencyColumn: "currency", LabelColumn: "name"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Loyalty", sp.GetRequiredService<LoyaltyDbContext>(), Tables));
}
