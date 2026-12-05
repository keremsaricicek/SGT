namespace Sgt.Modules.HumanResources.Application.Documents;

/// <summary>
/// Belge kökü zorunlu yapılandırmadır (<c>HumanResources:DocumentRoot</c>): yeniden dağıtımda şifreli özlük belgeleri kaybolmasın.
/// Yalnızca geliştirmede geçici dizine düşer. Dizin yedek kapsamındadır (ADR-0005).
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
            ? Path.Combine(Path.GetTempPath(), "sgt-hr-documents")
            : throw new InvalidOperationException("HumanResources:DocumentRoot yapılandırılmalıdır (kalıcı ve yedeklenen bir dizin).");
    }
}
