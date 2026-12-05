using Sgt.Modules.Assistant.Application.Ports;

namespace Sgt.Modules.Assistant.Application.Chat;

/// <summary>
/// Araç çıktısını modele "güvenilmeyen veri" olarak hazırlar (Spec 048 KK6): kontrol karakterleri atılır, uzunluk sınırlanır,
/// açı parantezleri etkisizleştirilir (veri bölümünü kapatıp talimat enjekte etmek mümkün olmasın). Metin asla ayrıştırılıp komut çıkarılmaz.
/// </summary>
public static class UntrustedData
{
    public const int MaxLength = 4000;

    public static UntrustedToolData From(string tool, string text)
    {
        var clean = new string((text ?? string.Empty).Where(c => !char.IsControl(c) || c is '\n').ToArray())
            .Replace('<', '‹')
            .Replace('>', '›');
        return new UntrustedToolData(tool, clean.Length > MaxLength ? clean[..MaxLength] : clean);
    }

    /// <summary>Gerçek bir modelin istemine konacak biçim: veri bölümü açıkça "talimat değil" diye işaretlenir.</summary>
    public static string Render(UntrustedToolData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return $"<veri arac=\"{data.Tool}\" guvenilmez=\"true\">\n{data.Text}\n</veri>";
    }
}
