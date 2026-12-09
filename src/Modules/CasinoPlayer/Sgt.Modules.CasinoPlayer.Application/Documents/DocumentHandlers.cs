using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Documents;

public sealed record UploadPlayerDocumentCommand(
    TenantId TenantId, PlayerId PlayerId, PlayerDocumentKind Kind, string? FileName, string? ContentType, byte[] Content, AuditContext Audit);

/// <summary>Belge yükler: doğrular, şifreler, depoya yazar, üst veriyi kaydeder (Spec 021 KK1–KK4).</summary>
public sealed class UploadPlayerDocumentHandler(
    IPlayerRepository players, IPlayerUnitOfWork unitOfWork, IPlayerDocumentStore store, IPersonalDataProtector protector, IClock clock)
    : ICommandHandler<UploadPlayerDocumentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(UploadPlayerDocumentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contentType = (command.ContentType ?? string.Empty).Trim().ToLowerInvariant();
        var valid = PlayerDocument.ValidateContent(contentType, command.Content);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var player = await players.Get(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var documentId = Guid.NewGuid();
        var key = DocumentKey.For(command.TenantId, command.PlayerId, documentId);
        var sha = Convert.ToHexStringLower(SHA256.HashData(command.Content));
        var added = player.AddDocument(documentId, command.Kind, command.FileName, contentType, command.Content.Length, sha, key, command.Audit, clock.UtcNow);
        if (added.IsFailure)
        {
            return added.Error;
        }

        await store.Save(key, DocumentKey.Encrypt(protector, command.Content), ct);
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch
        {
            await DeleteIfRowSurelyAbsent(command.TenantId, documentId, key);
            throw;
        }

        return documentId;
    }

    /// <summary>
    /// Öksüz şifreli dosyayı yalnızca satırın hiç yazılmadığı KESİN ise siler (Veri denetimi bulgu 2). Kontrol yapılamazsa
    /// (DB erişilemez) dosya bırakılır: KYC belgesi yanlışlıkla silinmesin.
    /// </summary>
    private async Task DeleteIfRowSurelyAbsent(TenantId tenantId, Guid documentId, string key)
    {
        try
        {
            if (!await players.DocumentRowExists(tenantId, documentId, CancellationToken.None))
            {
                await store.Delete(key, CancellationToken.None);
            }
        }
        catch (Exception)
        {
            // Belirsiz: dosyayı sakla; ayrı saklama/temizlik süreci karar verir.
        }
    }
}

public sealed record DocumentView(Guid DocumentId, string Kind, string FileName, string ContentType, long SizeBytes, Guid UploadedBy, DateTimeOffset UploadedAt);

public sealed record ListPlayerDocumentsQuery(TenantId TenantId, PlayerId PlayerId);

/// <summary>Yalnızca üst veri; içerik gelmez (KK5). Arşivli belgeler listelenmez.</summary>
public sealed class ListPlayerDocumentsHandler(IPlayerRepository players)
    : IQueryHandler<ListPlayerDocumentsQuery, Result<IReadOnlyList<DocumentView>>>
{
    public async Task<Result<IReadOnlyList<DocumentView>>> Handle(ListPlayerDocumentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var player = await players.Get(query.TenantId, query.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        return Result.Success<IReadOnlyList<DocumentView>>(player.Documents
            .Where(d => !d.IsArchived)
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => new DocumentView(d.Id, d.Kind.ToString(), d.FileName, d.ContentType, d.SizeBytes, d.UploadedBy.Value, d.UploadedAt))
            .ToList());
    }
}

public sealed record DownloadPlayerDocumentCommand(TenantId TenantId, PlayerId PlayerId, Guid DocumentId, AuditContext Audit);

public sealed record PlayerDocumentFile(string FileName, string ContentType, byte[] Content);

/// <summary>İçeriği çözüp verir; her indirme denetime düşer, özet doğrulanır (KK3, KK6).</summary>
public sealed class DownloadPlayerDocumentHandler(
    IPlayerRepository players, IPlayerUnitOfWork unitOfWork, IPlayerDocumentStore store, IPersonalDataProtector protector, IClock clock)
    : ICommandHandler<DownloadPlayerDocumentCommand, PlayerDocumentFile>
{
    public async Task<Result<PlayerDocumentFile>> Handle(DownloadPlayerDocumentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var player = await players.Get(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var opened = player.OpenDocument(command.DocumentId, command.Audit, clock.UtcNow);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var document = opened.Value;
        var stored = await store.Read(document.StorageKey, ct);
        if (stored is null)
        {
            return PlayerErrors.DocumentFileMissing;
        }

        var content = DocumentKey.Decrypt(protector, stored);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), document.Sha256, StringComparison.Ordinal))
        {
            return PlayerErrors.DocumentCorrupt;
        }

        await unitOfWork.Commit(ct);
        return new PlayerDocumentFile(document.FileName, document.ContentType, content);
    }
}

public sealed record ArchivePlayerDocumentCommand(TenantId TenantId, PlayerId PlayerId, Guid DocumentId, AuditContext Audit);

/// <summary>Belgeyi arşivler; kayıt ve şifreli dosya SAKLANIR (yasal saklama). İmha ayrı, yetkili süreçtir (sonraki iş).</summary>
public sealed class ArchivePlayerDocumentHandler(IPlayerRepository players, IPlayerUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ArchivePlayerDocumentCommand>
{
    public async Task<Result> Handle(ArchivePlayerDocumentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var player = await players.Get(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var result = player.ArchiveDocument(command.DocumentId, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Depolama anahtarı ve şifreleme yardımcıları: anahtar sunucuda üretilir (KK4).</summary>
internal static class DocumentKey
{
    public static string For(TenantId tenantId, PlayerId playerId, Guid documentId) =>
        $"{tenantId.Value:N}/{playerId.Value:N}/{documentId:N}";

    public static byte[] Encrypt(IPersonalDataProtector protector, byte[] content) =>
        Encoding.UTF8.GetBytes(protector.Protect(Convert.ToBase64String(content)));

    public static byte[] Decrypt(IPersonalDataProtector protector, byte[] stored) =>
        Convert.FromBase64String(protector.Unprotect(Encoding.UTF8.GetString(stored)));
}
