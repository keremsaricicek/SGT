using System.Globalization;
using System.Security.Cryptography;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application;

/// <summary>Denetim olayı kurucusu: her personel adımı aynı biçimde StaffChangedV1 üretir (kişisel veri yok).</summary>
internal static class Staff
{
    public static StaffChangedV1 Changed(Employee employee, AuditContext audit, DateTimeOffset at, Guid subjectId, string change, string detail = "") =>
        new(Guid.NewGuid(), audit.CorrelationId, at, employee.TenantId, audit, subjectId, employee.Number.Value, change, detail);
}

/// <summary>Personel dışı konular (aday, kara liste) için denetim olayı; Label personel numarası yerine konu etiketidir (kişisel veri yok).</summary>
internal static class StaffAudit
{
    public static StaffChangedV1 For(TenantId tenantId, AuditContext audit, DateTimeOffset at, Guid subjectId, string label, string change, string detail = "") =>
        new(Guid.NewGuid(), audit.CorrelationId, at, tenantId, audit, subjectId, label, change, detail);
}

/// <summary>İmleç ve sayfa yardımcıları: "ticks.guid" (zaman + kimlik) ve sayısal imleçler.</summary>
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

    public static (long? Value, bool Valid) ParseNumber(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return (null, true);
        }

        return long.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (n, true) : (null, false);
    }
}

/// <summary>Sayfa sonucu: öğeler + sonraki imleç (yoksa null).</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Deterministik olay kimliği: (tenant, nesne, ek) → SHA-256'dan GUID; tekrar çalıştırmada aynı olay.</summary>
internal static class DeterministicEventId
{
    public static Guid For(TenantId tenantId, Guid subjectId, string purpose)
    {
        var text = System.Text.Encoding.UTF8.GetBytes(purpose);
        var input = new byte[32 + text.Length];
        tenantId.Value.TryWriteBytes(input, bigEndian: true, out _);
        subjectId.TryWriteBytes(input.AsSpan(16), bigEndian: true, out _);
        text.CopyTo(input, 32);
        return new Guid(SHA256.HashData(input).AsSpan(0, 16), bigEndian: true);
    }
}

/// <summary>Ücret adımı denetim olayı kurucusu (PayrollChangedV1; kişisel veri yok).</summary>
internal static class Pay
{
    public static PayrollChangedV1 Changed(TenantId tenantId, AuditContext audit, DateTimeOffset at, string subject, Guid subjectId, string change, string detail = "") =>
        new(Guid.NewGuid(), audit.CorrelationId, at, tenantId, audit, subject, subjectId, change, detail);

    public static string Verb(bool approve) => approve ? "Approved" : "Rejected";
}

internal static class PageMapping
{
    public static Page<TView> Map<TItem, TView>(IReadOnlyList<TItem> rows, int limit, Func<TItem, TView> view, Func<TItem, (DateTimeOffset At, Guid Id)> key)
    {
        var items = rows.Take(limit).ToList();
        return new Page<TView>(items.Select(view).ToList(), rows.Count > limit ? Cursors.Encode(key(items[^1]).At, key(items[^1]).Id) : null);
    }
}
