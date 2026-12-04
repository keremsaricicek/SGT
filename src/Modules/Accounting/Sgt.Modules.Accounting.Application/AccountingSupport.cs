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

internal static class DeterministicId
{
    /// <summary>Kaynak olay kimliği + sıra → sabit yevmiye/askı kimliği (tekrar işlemede aynı kayıt, çift yazım yok).</summary>
    public static Guid For(Guid sourceEventId, int seq, string purpose)
    {
        Span<byte> input = stackalloc byte[16 + sizeof(int) + 1];
        sourceEventId.TryWriteBytes(input);
        BitConverter.TryWriteBytes(input[16..], seq);
        input[^1] = (byte)purpose[0];
        return new Guid(SHA256.HashData(input)[..16]);
    }
}
