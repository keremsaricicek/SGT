using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Slot.Infrastructure.Persistence;

namespace Sgt.Modules.Slot.Infrastructure;

/// <summary>Bu modülün bekleyen dört göz talepleri ortak onay kutusuna açılır (Spec 071). Tablo/izin/karar yolu sabittir; yeni talep türü = bir satır.</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("slot.handpays", "El ödemesi", "slot.jackpot:approve", "/api/v1/slot/handpays/{id}/decide", AmountColumn: "gross_amount", CurrencyColumn: "currency", LabelColumn: "asset_number"),
        new("slot.drop_count_reversals", "Slot sayım ters kaydı", "slot.drop_count:approve_reversal", "/api/v1/slot/drop-count-reversals/{id}/decide"),
        new("slot.state_corrections", "Makine durum düzeltmesi", "slot.inventory:approve_correction", "/api/v1/slot/state-corrections/{id}/decide"),
        new("slot.tito_tickets", "TITO bilet bozdurma (eşik üstü)", "cage.tito:approve", "/api/v1/slot/tito/{id}/redeem-decision", Where: "status = 'RedeemApproval'", RequesterColumn: "redeem_by", RequestedAtColumn: "redeem_requested_at", AmountColumn: "amount", CurrencyColumn: "currency"),
        new("slot.tito_tickets", "TITO bilet iptali", "slot.tito:void_approve", "/api/v1/slot/tito/{id}/void-decision", Where: "status = 'VoidPending'", RequesterColumn: "void_requested_by", RequestedAtColumn: "issued_at", AmountColumn: "amount", CurrencyColumn: "currency"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Slot", sp.GetRequiredService<SlotDbContext>(), Tables));
}
