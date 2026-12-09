using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Mapping;

/// <summary>
/// Kaynak anahtarı başına varsayılan hesap eşlemesi (Spec 052 KK1). Yalnız standart hesap planı kodlarını kullanır; vergi oranı yoktur (oran yapılandırılır).
/// Tesis muhasebecisi bunları dört gözlü öneriyle değiştirebilir; tohum var olan eşlemeye dokunmaz.
/// Tutar işareti taraf çevirir (negatif tutar borç/alacağı ters çevirir).
/// </summary>
public static class DefaultMappingCatalog
{
    public static IReadOnlyList<PostingMapping> All { get; } =
    [
        // Oyuncu hesabı (393 = oyuncu mevduatı/fiş yükümlülüğü). HandResult tutarı oyuncu lehine pozitiftir: kumarhane geliri azalır, yükümlülük artar.
        new("player_account.BuyIn", "100", "393", null, null),
        new("player_account.HandResult", "600", "393", null, null),
        new("player_account.CashOut", "393", "100", null, null),
        new("player_account.Discount", "611", "393", null, null),
        new("player_account.CryptoPurchase", "108", "393", null, null),
        new("player_account.ChipAdjustment", "100", "393", null, null),
        new("marker.Approved", "120", "393", null, null),
        new("marker.Repaid", "100", "120", null, null),
        new("cash_comp.Granted", "771", "395", null, null),
        new("cash_comp.Paid", "395", "100", null, null),
        new("vault.ExternalIn", "100", "102", null, null),
        new("vault.ExternalOut", "102", "100", null, null),

        // F&B. fb.room_charge borç hesabı (120), otel tahsilat/gelir eşlemelerinin misafir folio alacağı hesabıyla aynıdır (çifte kayıt koruması).
        new("fb.cash_received", "100", "600", null, null),
        new("fb.room_charge", "120", "600", null, null),
        new("fb.comp_redeemed", "771", "600", null, null),

        // Otel folio.
        new("hotel.charge.room", "120", "600", null, null),
        new("hotel.charge.spa", "120", "600", null, null),
        new("hotel.charge.meeting_room", "120", "600", null, null),
        new("hotel.charge.laundry", "120", "600", null, null),
        new("hotel.charge.other", "120", "600", null, null),
        new("hotel.charge.food_beverage", "120", "600", null, null),
        new("hotel.payment.cash", "100", "120", null, null),
        new("hotel.payment.card", "102", "120", null, null),
        new("hotel.payment.bank_transfer", "102", "120", null, null),
        new("hotel.payment.comp", "771", "120", null, null),
        new("hotel.deposit.cash", "100", "340", null, null),
        new("hotel.deposit.card", "102", "340", null, null),
        new("hotel.deposit.bank_transfer", "102", "340", null, null),
        new("hotel.city_ledger.settlement", "102", "120", null, null),

        // İK/bordro (335 = personele borçlar; 336 = ödenecek bahşiş; 196 = personel avansları).
        new("payroll.salary_expense", "720", "335", null, null),
        new("payroll.employer_social", "720", "361", null, null),
        new("payroll.withholdings", "335", "360", null, null),
        new("payroll.tronc_paid", "336", "335", null, null),
        new("payroll.advance_recovery", "335", "196", null, null),
        new("payroll.other_deduction", "335", "136", null, null),
        new("payroll.net_paid", "335", "102", null, null),
        new("staff_advance.approved", "196", "100", null, null),
        new("tronc.distributed", "108", "336", null, null),
    ];
}
