using System.Globalization;
using System.Security.Cryptography;
using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Contracts;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application;

/// <summary>Denetim olayı kurucusu: her adım aynı biçimde AccountingChangedV1 üretir.</summary>
internal static class Changes
{
    public static AccountingChangedV1 Of(TenantId tenantId, AuditContext audit, DateTimeOffset at, Guid subjectId, string change, string detail, IReadOnlyList<AccountingLineDto>? lines = null) =>
        new(Guid.NewGuid(), audit.CorrelationId, at, tenantId, audit, subjectId, change, detail, lines ?? []);

    public static IReadOnlyList<AccountingLineDto> Dto(Journal journal) =>
        journal.Lines.Select(l => new AccountingLineDto(l.AccountCode, l.Currency, l.Amount, l.RateTry)).ToList();
}

/// <summary>İmleç ayrıştırma: "ticks.guid" (zaman + kimlik) ve sayısal imleçler.</summary>
internal static class Cursors
{
    public const int MaxLimit = 100;

    public static int Limit(int requested) => Math.Clamp(requested <= 0 ? 50 : requested, 1, MaxLimit);

    public static string Encode(DateTimeOffset at, Guid id) => $"{at.UtcTicks}.{id}";

    public static (DateTimeOffset? At, Guid? Id, bool Valid) Parse(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return (null, null, true);
        }

        var parts = cursor.Split('.', 2);
        return parts.Length == 2 && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id, true)
            : (null, null, false);
    }
}

/// <summary>
/// Otomatik yevmiye/askı/ters kayıt kimlikleri: (tenant, kaynak kimliği, sıra, amaç) → anahtarlı HMAC-SHA256 (sunucu sırrı, <c>Security:AccountingIdKey</c>).
/// Anahtar bilinmeden kimlik önceden hesaplanamaz; ayrıca çıktı UUID sürüm 8 olarak işaretlenir ve elle yevmiye kimliği olarak REDDEDİLİR
/// (<see cref="IsReserved"/>), böylece elle kayıt otomatik kaydın kimliğini ele geçiremez.
/// </summary>
public sealed class DeterministicIds
{
    public const int MinKeyBytes = 32;
    private const byte ReservedVersion = 0x80;

    private readonly byte[] _key;

    public DeterministicIds(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length < MinKeyBytes)
        {
            throw new ArgumentException($"Kimlik anahtarı en az {MinKeyBytes} bayt olmalıdır.", nameof(key));
        }

        _key = (byte[])key.Clone();
    }

    public static DeterministicIds FromBase64(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            throw new InvalidOperationException("Security:AccountingIdKey tanımlı değil.");
        }

        return new DeterministicIds(Convert.FromBase64String(base64));
    }

    /// <summary>Kaynak kimliği + sıra → sabit yevmiye/askı kimliği (tekrar işlemede aynı kayıt, çift yazım yok).</summary>
    public Guid For(TenantId tenantId, Guid sourceId, int seq, string purpose)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);
        var purposeBytes = System.Text.Encoding.UTF8.GetBytes(purpose);
        var input = new byte[16 + 16 + sizeof(int) + purposeBytes.Length];
        tenantId.Value.TryWriteBytes(input, bigEndian: true, out _);
        sourceId.TryWriteBytes(input.AsSpan(16), bigEndian: true, out _);
        BitConverter.TryWriteBytes(input.AsSpan(32), seq);
        purposeBytes.CopyTo(input, 36);
        var hash = HMACSHA256.HashData(_key, input)[..16];
        hash[6] = (byte)((hash[6] & 0x0F) | ReservedVersion);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash, bigEndian: true);
    }

    /// <summary>Sistemin ürettiği (sürüm 8) kimlik mi; elle yevmiye kimliği olamaz.</summary>
    public static bool IsReserved(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _);
        return (bytes[6] & 0xF0) == ReservedVersion;
    }
}
