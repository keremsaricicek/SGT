namespace Sgt.Modules.Accounting.Domain;

public sealed record StandardAccount(string Code, string Name, AccountKind Kind);

/// <summary>
/// Türkiye Tek Düzen Hesap Planı ana hesaplarından, casino/otel işletmesinin kullandığı seçki (Spec 034 KK2).
/// Alt hesaplar (ör. 100.01 TL kasa) işletme tarafından eklenir. Kod ve tür tek düzen sınıflamasına uyar.
/// </summary>
public static class StandardChart
{
    public static IReadOnlyList<StandardAccount> Accounts { get; } =
    [
        new("100", "Kasa", AccountKind.Asset),
        new("101", "Alınan Çekler", AccountKind.Asset),
        new("102", "Bankalar", AccountKind.Asset),
        new("108", "Diğer Hazır Değerler", AccountKind.Asset),
        new("120", "Alıcılar", AccountKind.Asset),
        new("121", "Alacak Senetleri", AccountKind.Asset),
        new("136", "Diğer Çeşitli Alacaklar", AccountKind.Asset),
        new("150", "İlk Madde ve Malzeme", AccountKind.Asset),
        new("153", "Ticari Mallar", AccountKind.Asset),
        new("180", "Gelecek Aylara Ait Giderler", AccountKind.Asset),
        new("190", "Devreden KDV", AccountKind.Asset),
        new("196", "Personel Avansları", AccountKind.Asset),
        new("253", "Tesis, Makine ve Cihazlar", AccountKind.Asset),
        new("255", "Demirbaşlar", AccountKind.Asset),
        new("257", "Birikmiş Amortismanlar (-)", AccountKind.Asset),
        new("300", "Banka Kredileri", AccountKind.Liability),
        new("320", "Satıcılar", AccountKind.Liability),
        new("321", "Borç Senetleri", AccountKind.Liability),
        new("335", "Personele Borçlar", AccountKind.Liability),
        new("336", "Diğer Çeşitli Borçlar", AccountKind.Liability),
        new("340", "Alınan Sipariş Avansları", AccountKind.Liability),
        new("360", "Ödenecek Vergi ve Fonlar", AccountKind.Liability),
        new("361", "Ödenecek Sosyal Güvenlik Kesintileri", AccountKind.Liability),
        new("391", "Hesaplanan KDV", AccountKind.Liability),
        new("393", "Oyuncu Mevduatı ve Fiş Yükümlülüğü", AccountKind.Liability),
        new("395", "Ödenecek Comp ve Ödül Yükümlülüğü", AccountKind.Liability),
        new("500", "Sermaye", AccountKind.Equity),
        new("570", "Geçmiş Yıllar Kârları", AccountKind.Equity),
        new("580", "Geçmiş Yıllar Zararları (-)", AccountKind.Equity),
        new("590", "Dönem Net Kârı", AccountKind.Equity),
        new("591", "Dönem Net Zararı (-)", AccountKind.Equity),
        new("600", "Yurt İçi Satışlar", AccountKind.Income),
        new("601", "Yurt Dışı Satışlar", AccountKind.Income),
        new("602", "Diğer Gelirler", AccountKind.Income),
        new("610", "Satıştan İadeler (-)", AccountKind.Income),
        new("611", "Satış İskontoları (-)", AccountKind.Income),
        new("620", "Satılan Mamuller Maliyeti (-)", AccountKind.Expense),
        new("621", "Satılan Ticari Mallar Maliyeti (-)", AccountKind.Expense),
        new("630", "Araştırma ve Geliştirme Giderleri (-)", AccountKind.Expense),
        new("631", "Pazarlama, Satış ve Dağıtım Giderleri (-)", AccountKind.Expense),
        new("632", "Genel Yönetim Giderleri (-)", AccountKind.Expense),
        new("642", "Faiz Gelirleri", AccountKind.Income),
        new("646", "Kambiyo Kârları", AccountKind.Income),
        new("656", "Kambiyo Zararları (-)", AccountKind.Expense),
        new("660", "Kısa Vadeli Borçlanma Giderleri (-)", AccountKind.Expense),
        new("689", "Diğer Olağan Dışı Gider ve Zararlar (-)", AccountKind.Expense),
        new("710", "Direkt İlk Madde ve Malzeme Giderleri", AccountKind.Expense),
        new("720", "Direkt İşçilik Giderleri", AccountKind.Expense),
        new("730", "Genel Üretim Giderleri", AccountKind.Expense),
        new("770", "Genel Yönetim Giderleri", AccountKind.Expense),
        new("771", "Comp ve İkram Giderleri", AccountKind.Expense),
    ];
}
