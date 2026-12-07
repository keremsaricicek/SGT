using System.Globalization;

namespace Sgt.BuildingBlocks.Printing;

/// <summary>Baskı dili. Desteklenen: tr, en (arayüzle aynı).</summary>
public static class PrintLocale
{
    public const string Turkish = "tr";
    public const string English = "en";

    /// <summary>Bilinmeyen/boş dil Türkçe'ye düşer (varsayılan arayüz dili).</summary>
    public static string Normalize(string? locale) =>
        string.Equals(locale?.Trim(), English, StringComparison.OrdinalIgnoreCase) ? English : Turkish;
}

/// <summary>Kağıt biçimi: Slip = 80 mm fiş (dar, tek sütun), A4 = tam sayfa.</summary>
public enum PrintPaper
{
    Slip,
    A4,
}

public enum PrintAlign
{
    Left,
    Right,
}

public sealed record PrintField(string Label, string Value);

/// <summary>Başlıklı tablo; <see cref="RightAlignedColumns"/> sayısal sütunlardır.</summary>
public sealed record PrintTable(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<int> RightAlignedColumns);

/// <summary>
/// Şablondan çıkan, sunum biçiminden bağımsız belge modeli. Metinler hazır (yerelleştirilmiş) gelir; renderer yalnız dizer.
/// Kişisel/sağlık verisi şablonlara konmaz (yalnız kimlik/ad kısaltması gerekiyorsa çağıran maskeler).
/// </summary>
public sealed record PrintDocument(
    string Title,
    string Locale,
    PrintPaper Paper,
    IReadOnlyList<PrintField> Header,
    IReadOnlyList<PrintTable> Tables,
    IReadOnlyList<string> Footer);

/// <summary>PDF üretim servisi (Infrastructure'da uygulanır; lisansı uygun kütüphane arkasında).</summary>
public interface IPdfRenderer
{
    /// <summary>Belgeyi PDF baytlarına çevirir; Türkçe karakterler (ğ ş ı İ ö ü ç) desteklenir.</summary>
    byte[] Render(PrintDocument document);
}

/// <summary>Tutar ve zaman biçimleri (dile göre; kültür verisine bağımlı değil).</summary>
public static class PrintFormat
{
    public static string Amount(decimal amount, string locale)
    {
        var text = amount.ToString("N2", CultureInfo.InvariantCulture); // 1,234.50
        return PrintLocale.Normalize(locale) == PrintLocale.Turkish ? text.Replace(',', '\u0001').Replace('.', ',').Replace('\u0001', '.') : text;
    }

    public static string Money(Money money, string locale)
    {
        ArgumentNullException.ThrowIfNull(money);
        return $"{Amount(money.Amount, locale)} {money.Currency}";
    }

    /// <summary>İşletme (Asia/Famagusta) yerel saati; DB'de UTC tutulur.</summary>
    public static string LocalTime(DateTimeOffset utc, string locale)
    {
        var local = TimeZoneInfo.ConvertTime(utc, BusinessCalendar.TimeZone);
        return PrintLocale.Normalize(locale) == PrintLocale.Turkish
            ? local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}

/// <summary>Şablonların ortak yerelleştirilmiş sabit metinleri.</summary>
public static class PrintLabels
{
    private static readonly Dictionary<string, (string Tr, string En)> Table = new(StringComparer.Ordinal)
    {
        ["receipt.title"] = ("MAKBUZ", "RECEIPT"),
        ["receipt.no"] = ("Makbuz no", "Receipt no"),
        ["receipt.date"] = ("Tarih", "Date"),
        ["receipt.issuer"] = ("Düzenleyen", "Issued by"),
        ["receipt.payer"] = ("Ödeyen", "Payer"),
        ["receipt.description"] = ("Açıklama", "Description"),
        ["receipt.amount"] = ("Tutar", "Amount"),
        ["receipt.total"] = ("Toplam", "Total"),
        ["receipt.sign.payer"] = ("Teslim eden imza", "Payer signature"),
        ["receipt.sign.issuer"] = ("Teslim alan imza", "Receiver signature"),
        ["slip.title"] = ("KASA VARDİYA FİŞİ", "CAGE SHIFT SLIP"),
        ["slip.shift"] = ("Vardiya", "Shift"),
        ["slip.cashier"] = ("Kasiyer", "Cashier"),
        ["slip.terminal"] = ("Terminal", "Terminal"),
        ["slip.opened"] = ("Açılış", "Opened"),
        ["slip.closed"] = ("Kapanış", "Closed"),
        ["slip.open"] = ("Açık", "Open"),
        ["slip.balances"] = ("Beklenen bakiyeler", "Expected balances"),
        ["slip.counts"] = ("Kapanış sayımı", "Closing count"),
        ["slip.instrument"] = ("Araç", "Instrument"),
        ["slip.currency"] = ("Para birimi", "Currency"),
        ["slip.expected"] = ("Beklenen", "Expected"),
        ["slip.counted"] = ("Sayılan", "Counted"),
        ["slip.variance"] = ("Fark", "Variance"),
        ["slip.transactions"] = ("İşlem sayısı", "Transactions"),
        ["slip.note"] = ("Not", "Note"),
        ["slip.sign.cashier"] = ("Kasiyer imza", "Cashier signature"),
        ["slip.sign.supervisor"] = ("Süpervizör imza", "Supervisor signature"),
        ["print.generated"] = ("Üretim", "Generated"),
    };

    public static string Get(string locale, string key)
    {
        if (!Table.TryGetValue(key, out var pair))
        {
            throw new ArgumentException($"Bilinmeyen baskı metni: {key}", nameof(key));
        }

        return PrintLocale.Normalize(locale) == PrintLocale.English ? pair.En : pair.Tr;
    }
}
