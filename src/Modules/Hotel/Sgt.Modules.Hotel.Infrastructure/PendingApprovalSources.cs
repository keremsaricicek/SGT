using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure;
using Sgt.Modules.Hotel.Infrastructure.Persistence;

namespace Sgt.Modules.Hotel.Infrastructure;

/// <summary>Bu modülün bekleyen dört göz talepleri ortak onay kutusuna açılır (Spec 080). Tablo/izin/karar yolu sabittir; yeni talep türü = bir satır.</summary>
internal static class PendingApprovalSources
{
    private static readonly PendingApprovalTable[] Tables =
    [
        new("hotel.folio_reversals", "Folio düzeltmesi", "hotel.folios:reverse_approve", "/api/v1/hotel/folios/{extra}/reversals/{id}/decision", ExtraColumn: "folio_id"),
        new("hotel.tax_rate_proposals", "Vergi oranı önerisi", "hotel.settings:approve", "/api/v1/hotel/settings/tax/proposals/{id}/decision", RequesterColumn: "proposed_by", RequestedAtColumn: "proposed_at", LabelColumn: "rate_percent"),
        new("hotel.guest_anonymizations", "Misafir anonimleştirme", "hotel.guests:anonymize_approve", "/api/v1/hotel/guests/{extra}/anonymizations/{id}/decision", ExtraColumn: "guest_id"),
        new("hotel.reservations", "Rezervasyon onayı", "hotel.reservations:approve", "/api/v1/hotel/reservations/{id}/decision", Where: "status = 'Requested'", RequestedAtColumn: "created_at", AmountColumn: "total_amount", CurrencyColumn: "currency"),
    ];

    public static IServiceCollection AddPendingApprovalSource(this IServiceCollection services) =>
        services.AddScoped<IPendingApprovalSource>(sp => new SqlPendingApprovalSource("Hotel", sp.GetRequiredService<HotelDbContext>(), Tables));
}
