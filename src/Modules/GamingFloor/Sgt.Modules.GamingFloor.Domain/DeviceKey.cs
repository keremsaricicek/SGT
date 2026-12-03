using System.Security.Cryptography;

namespace Sgt.Modules.GamingFloor.Domain;

/// <summary>
/// Cihaz sırrı (Spec 027 KK2): sunucu üretir (256 bit rastgele), yalnız SHA-256 özeti saklanır; sır tek seferlik gösterilir.
/// Sır yüksek entropili olduğu için yavaş parola özeti gerekmez; karşılaştırma sabit zamanlıdır. Sır loga/olaya/denetime girmez.
/// </summary>
public static class DeviceKey
{
    public static string Generate() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Hash(string secret) => Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret)));

    /// <summary>Özet boşsa (anahtarsız eski kayıt) veya sır yoksa eşleşmez.</summary>
    public static bool Matches(string storedHash, string? presented)
    {
        if (string.IsNullOrEmpty(storedHash) || string.IsNullOrEmpty(presented))
        {
            return false;
        }

        var expected = System.Text.Encoding.ASCII.GetBytes(storedHash);
        var actual = System.Text.Encoding.ASCII.GetBytes(Hash(presented));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
