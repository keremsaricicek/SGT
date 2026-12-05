using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Domain;

public enum PlayerDocumentKind
{
    Identity,
    ProofOfAddress,
    SourceOfFunds,
    Other,
}

/// <summary>Yüklenmiş belge üst verisi. İçerik depolama portundadır; arşivleme kaydı silmez (Spec 021).</summary>
public sealed class PlayerDocument
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MaxFileNameLength = 200;

    private PlayerDocument(
        Guid id, PlayerDocumentKind kind, string fileName, string contentType, long sizeBytes, string sha256, string storageKey,
        UserId uploadedBy, DateTimeOffset uploadedAt, UserId? archivedBy, DateTimeOffset? archivedAt)
    {
        Id = id;
        Kind = kind;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        StorageKey = storageKey;
        UploadedBy = uploadedBy;
        UploadedAt = uploadedAt;
        ArchivedBy = archivedBy;
        ArchivedAt = archivedAt;
    }

    public Guid Id { get; }

    public PlayerDocumentKind Kind { get; }

    public string FileName { get; }

    public string ContentType { get; }

    public long SizeBytes { get; }

    /// <summary>Şifrelenmeden önceki içeriğin SHA-256 özeti (hex, küçük harf).</summary>
    public string Sha256 { get; }

    public string StorageKey { get; }

    public UserId UploadedBy { get; }

    public DateTimeOffset UploadedAt { get; }

    public UserId? ArchivedBy { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    /// <summary>İzinli içerik türü ve ilk baytların uyuşması (KK1).</summary>
    public static Result ValidateContent(string contentType, ReadOnlySpan<byte> content)
    {
        if (content.Length == 0)
        {
            return PlayerErrors.FileEmpty;
        }

        if (content.Length > MaxBytes)
        {
            return PlayerErrors.FileTooLarge;
        }

        var matches = contentType switch
        {
            "application/pdf" => content.StartsWith("%PDF-"u8),
            "image/jpeg" => content.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            "image/png" => content.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            _ => (bool?)null,
        };
        return matches switch
        {
            null => PlayerErrors.FileTypeNotAllowed,
            false => PlayerErrors.FileContentMismatch,
            _ => Result.Success(),
        };
    }

    /// <summary>Yoldan arındırılmış ad; boşsa null.</summary>
    public static string? CleanFileName(string? name)
    {
        var last = (name ?? string.Empty).Replace('\\', '/').Split('/').Last().Trim();
        var cleaned = new string(last.Where(c => !char.IsControl(c)).ToArray());
        return cleaned.Length == 0 || cleaned.Length > MaxFileNameLength ? null : cleaned;
    }

    internal static PlayerDocument Create(
        Guid id, PlayerDocumentKind kind, string fileName, string contentType, long sizeBytes, string sha256, string storageKey,
        UserId uploadedBy, DateTimeOffset uploadedAt) =>
        new(id, kind, fileName, contentType, sizeBytes, sha256, storageKey, uploadedBy, uploadedAt, null, null);

    public static PlayerDocument Restore(
        Guid id, PlayerDocumentKind kind, string fileName, string contentType, long sizeBytes, string sha256, string storageKey,
        UserId uploadedBy, DateTimeOffset uploadedAt, UserId? archivedBy, DateTimeOffset? archivedAt) =>
        new(id, kind, fileName, contentType, sizeBytes, sha256, storageKey, uploadedBy, uploadedAt, archivedBy, archivedAt);

    internal void Archive(UserId by, DateTimeOffset at)
    {
        ArchivedBy = by;
        ArchivedAt = at;
    }
}
