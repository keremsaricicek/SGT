using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Documents;

public sealed record UploadEmployeeDocumentCommand(
    TenantId TenantId, EmployeeId EmployeeId, EmployeeDocumentKind Kind, string? FileName, string? ContentType, byte[] Content, AuditContext Audit);

/// <summary>Belge yükler: doğrular, şifreler, depoya yazar, üst veriyi kaydeder (Spec 037 KK6). Öksüz dosya yalnız satır KESİN yoksa silinir.</summary>
public sealed class UploadEmployeeDocumentHandler(
    IEmployeeRepository employees, IEmployeeDocumentRepository documents, IEmployeeDocumentStore store, IPersonalDataProtector protector, IHrUnitOfWork unitOfWork, IHrOutbox outbox, IClock clock)
    : ICommandHandler<UploadEmployeeDocumentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(UploadEmployeeDocumentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contentType = (command.ContentType ?? string.Empty).Trim().ToLowerInvariant();
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        if (employee is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var documentId = Guid.NewGuid();
        var key = DocumentKey.For(command.TenantId, command.EmployeeId, documentId);
        var sha = Convert.ToHexStringLower(SHA256.HashData(command.Content));
        var created = EmployeeDocument.Create(documentId, employee, command.Kind, command.FileName, contentType, command.Content, sha, key, command.Audit, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        documents.Add(created.Value);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, documentId, "DocumentUploaded", command.Kind.ToString()));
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

    private async Task DeleteIfRowSurelyAbsent(TenantId tenantId, Guid documentId, string key)
    {
        try
        {
            if (!await documents.RowExists(tenantId, documentId, CancellationToken.None))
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

public sealed record EmployeeDocumentView(Guid DocumentId, string Kind, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt);

public sealed record ListEmployeeDocumentsQuery(TenantId TenantId, EmployeeId EmployeeId);

/// <summary>Yalnızca üst veri; içerik gelmez. Arşivli belgeler listelenmez.</summary>
public sealed class ListEmployeeDocumentsHandler(IEmployeeRepository employees, IEmployeeDocumentRepository documents)
    : IQueryHandler<ListEmployeeDocumentsQuery, Result<IReadOnlyList<EmployeeDocumentView>>>
{
    public async Task<Result<IReadOnlyList<EmployeeDocumentView>>> Handle(ListEmployeeDocumentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await employees.Get(query.TenantId, query.EmployeeId, ct) is null)
        {
            return HrErrors.EmployeeNotFound;
        }

        var list = await documents.List(query.TenantId, query.EmployeeId, 200, ct);
        return Result.Success<IReadOnlyList<EmployeeDocumentView>>(list.Where(d => !d.IsArchived)
            .Select(d => new EmployeeDocumentView(d.Id, d.Kind.ToString(), d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt)).ToList());
    }
}

public sealed record DownloadEmployeeDocumentCommand(TenantId TenantId, EmployeeId EmployeeId, Guid DocumentId, AuditContext Audit);

public sealed record EmployeeDocumentFile(string FileName, string ContentType, byte[] Content);

/// <summary>İçeriği çözüp verir; her indirme denetime düşer (olay dosya okunduktan sonra aynı işlemde yazılır), özet doğrulanır.</summary>
public sealed class DownloadEmployeeDocumentHandler(
    IEmployeeRepository employees, IEmployeeDocumentRepository documents, IEmployeeDocumentStore store, IPersonalDataProtector protector, IHrUnitOfWork unitOfWork, IHrOutbox outbox, IClock clock)
    : ICommandHandler<DownloadEmployeeDocumentCommand, EmployeeDocumentFile>
{
    public async Task<Result<EmployeeDocumentFile>> Handle(DownloadEmployeeDocumentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        var document = await documents.Get(command.TenantId, command.EmployeeId, command.DocumentId, ct);
        if (employee is null || document is null)
        {
            return employee is null ? HrErrors.EmployeeNotFound : HrErrors.DocumentNotFound;
        }

        if (document.IsArchived)
        {
            return HrErrors.DocumentArchived;
        }

        var stored = await store.Read(document.StorageKey, ct);
        if (stored is null)
        {
            return HrErrors.DocumentFileMissing;
        }

        var content = DocumentKey.Decrypt(protector, stored);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), document.Sha256, StringComparison.Ordinal))
        {
            return HrErrors.DocumentCorrupt;
        }

        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, document.Id, "DocumentDownloaded", document.Kind.ToString()));
        await unitOfWork.Commit(ct);
        return new EmployeeDocumentFile(document.FileName, document.ContentType, content);
    }
}

public sealed record ArchiveEmployeeDocumentCommand(TenantId TenantId, EmployeeId EmployeeId, Guid DocumentId, AuditContext Audit);

/// <summary>Belgeyi arşivler; kayıt ve şifreli dosya SAKLANIR (yasal saklama). İmha ayrı, yetkili süreçtir.</summary>
public sealed class ArchiveEmployeeDocumentHandler(IEmployeeRepository employees, IEmployeeDocumentRepository documents, IHrOutbox outbox, IHrUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ArchiveEmployeeDocumentCommand>
{
    public async Task<Result> Handle(ArchiveEmployeeDocumentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.Get(command.TenantId, command.EmployeeId, ct);
        var document = await documents.Get(command.TenantId, command.EmployeeId, command.DocumentId, ct);
        if (employee is null || document is null)
        {
            return employee is null ? HrErrors.EmployeeNotFound : HrErrors.DocumentNotFound;
        }

        var result = document.Archive();
        if (result.IsFailure)
        {
            return result;
        }

        documents.SaveArchive(document);
        outbox.Add(Staff.Changed(employee, command.Audit, clock.UtcNow, document.Id, "DocumentArchived", document.Kind.ToString()));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Depolama anahtarı ve şifreleme yardımcıları: anahtar sunucuda üretilir.</summary>
internal static class DocumentKey
{
    public static string For(TenantId tenantId, EmployeeId employeeId, Guid documentId) =>
        $"{tenantId.Value:N}/{employeeId.Value:N}/{documentId:N}";

    public static byte[] Encrypt(IPersonalDataProtector protector, byte[] content) =>
        Encoding.UTF8.GetBytes(protector.Protect(Convert.ToBase64String(content)));

    public static byte[] Decrypt(IPersonalDataProtector protector, byte[] stored) =>
        Convert.FromBase64String(protector.Unprotect(Encoding.UTF8.GetString(stored)));
}
