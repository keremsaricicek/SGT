using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

public enum EmployeeDocumentKind
{
    Identity,
    Contract,
    WorkPermit,
    Certificate,
    Other,
}

/// <summary>Özlük belgesi üst verisi; içerik şifreli dosya deposundadır. Arşivlenince dosya silinmez.</summary>
public sealed class EmployeeDocument
{
    public const int MaxBytes = 5 * 1024 * 1024;

    private EmployeeDocument(
        Guid id, TenantId tenantId, EmployeeId employeeId, EmployeeDocumentKind kind, string fileName, string contentType,
        long sizeBytes, string sha256, string storageKey, bool isArchived, AuditContext uploadAudit, DateTimeOffset uploadedAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Kind = kind;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        StorageKey = storageKey;
        IsArchived = isArchived;
        UploadAudit = uploadAudit;
        UploadedAt = uploadedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public EmployeeDocumentKind Kind { get; }

    public string FileName { get; }

    public string ContentType { get; }

    public long SizeBytes { get; }

    public string Sha256 { get; }

    public string StorageKey { get; }

    public bool IsArchived { get; private set; }

    public AuditContext UploadAudit { get; }

    public DateTimeOffset UploadedAt { get; }

    public static Result<EmployeeDocument> Create(
        Guid id, Employee employee, EmployeeDocumentKind kind, string? fileName, string contentType, ReadOnlySpan<byte> content,
        string sha256, string storageKey, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        var valid = ValidateContent(contentType, content);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (!Enum.IsDefined(kind))
        {
            return HrErrors.InvalidDocument;
        }

        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var name = Path.GetFileName((fileName ?? string.Empty).Trim());
        if (name.Length is 0 or > 200)
        {
            return HrErrors.InvalidDocument;
        }

        return new EmployeeDocument(id, employee.TenantId, employee.Id, kind, name, contentType, content.Length, sha256, storageKey, false, audit, at);
    }

    public static EmployeeDocument Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, EmployeeDocumentKind kind, string fileName, string contentType,
        long sizeBytes, string sha256, string storageKey, bool isArchived, AuditContext uploadAudit, DateTimeOffset uploadedAt) =>
        new(id, tenantId, employeeId, kind, fileName, contentType, sizeBytes, sha256, storageKey, isArchived, uploadAudit, uploadedAt);

    /// <summary>İçerik türü ve ilk baytlar (imza) uyuşmalıdır; boş veya 5 MB üstü reddedilir.</summary>
    public static Result ValidateContent(string contentType, ReadOnlySpan<byte> content)
    {
        if (content.Length is 0 or > MaxBytes)
        {
            return HrErrors.InvalidDocument;
        }

        var ok = contentType switch
        {
            "application/pdf" => content.StartsWith("%PDF-"u8),
            "image/png" => content.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
            "image/jpeg" => content.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            _ => false,
        };
        return ok ? Result.Success() : HrErrors.InvalidDocument;
    }

    public Result Archive()
    {
        if (IsArchived)
        {
            return HrErrors.DocumentArchived;
        }

        IsArchived = true;
        return Result.Success();
    }
}
