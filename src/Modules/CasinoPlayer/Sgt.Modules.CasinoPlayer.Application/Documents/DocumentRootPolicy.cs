namespace Sgt.Modules.CasinoPlayer.Application.Documents;

/// <summary>
/// Belge kökü zorunlu yapılandırmadır (<c>CasinoPlayer:DocumentRoot</c>): yeniden dağıtımda şifreli belgeler kaybolmasın
/// (Veri denetimi bulgu 1). Yalnızca geliştirmede geçici dizine düşer. Dizin yedek kapsamındadır (bkz. ADR-0005).
/// </summary>
public static class DocumentRootPolicy
{
    public static string Resolve(string? configured, bool isDevelopment)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        return isDevelopment
            ? Path.Combine(Path.GetTempPath(), "sgt-player-documents")
            : throw new InvalidOperationException("CasinoPlayer:DocumentRoot yapılandırılmalıdır (kalıcı ve yedeklenen bir dizin).");
    }
}
