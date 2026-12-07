using Sgt.BuildingBlocks;

namespace Sgt.Modules.Configuration.Domain;

/// <summary>Bilinen kod listeleri (kapalı küme; yeni liste = yeni sabit). Kod listeleri para/değer kaydı değildir: düzenlenir, pasife alınır, silinmez.</summary>
public static class CodeListKinds
{
    public const string ReasonCode = "REASON_CODE";
    public const string PaymentMethod = "PAYMENT_METHOD";
    public const string DocumentType = "DOCUMENT_TYPE";
    public const string VoidReason = "VOID_REASON";
    public const string IncidentType = "INCIDENT_TYPE";

    public static readonly IReadOnlyList<string> All = [ReasonCode, PaymentMethod, DocumentType, VoidReason, IncidentType];

    public static string? Normalize(string? list)
    {
        var value = (list ?? string.Empty).Trim().ToUpperInvariant();
        return All.Contains(value) ? value : null;
    }
}

/// <summary>
/// Kod listesi kaydı: (tenant, liste, kod) anahtarlı. Kod bir kez tanımlanır ve DEĞİŞMEZ (geçmiş kayıtlar ona bağlı kalır); ad (TR/EN) ve sıra düzenlenir;
/// kayıt silinmez, yalnız pasife alınır/yeniden açılır. Adlara kişisel/sağlık verisi yazılmaz.
/// </summary>
public sealed class CodeListEntry
{
    public const int MaxNameLength = 100;
    public const int MaxSortOrder = 10_000;

    private CodeListEntry(TenantId tenantId, string list, string code, string nameTr, string nameEn, int sortOrder, bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt, AuditContext lastAudit)
    {
        TenantId = tenantId;
        List = list;
        Code = code;
        NameTr = nameTr;
        NameEn = nameEn;
        SortOrder = sortOrder;
        IsActive = isActive;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        LastAudit = lastAudit;
    }

    public TenantId TenantId { get; }

    public string List { get; }

    public string Code { get; }

    public string NameTr { get; private set; }

    public string NameEn { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public AuditContext LastAudit { get; private set; }

    public static Result<CodeListEntry> Define(TenantId tenantId, string? list, string? code, string? nameTr, string? nameEn, int sortOrder, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var l = CodeListKinds.Normalize(list);
        if (l is null)
        {
            return ConfigurationErrors.UnknownCodeList;
        }

        var c = NormalizeCode(code);
        if (c is null)
        {
            return ConfigurationErrors.InvalidEntryCode;
        }

        var names = ValidateNames(nameTr, nameEn, sortOrder);
        return names.IsFailure ? names.Error : new CodeListEntry(tenantId, l, c, names.Value.Tr, names.Value.En, sortOrder, true, now, now, audit);
    }

    public static CodeListEntry Restore(TenantId tenantId, string list, string code, string nameTr, string nameEn, int sortOrder, bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt, AuditContext lastAudit) =>
        new(tenantId, list, code, nameTr, nameEn, sortOrder, isActive, createdAt, updatedAt, lastAudit);

    public static string? NormalizeCode(string? code)
    {
        var value = (code ?? string.Empty).Trim().ToUpperInvariant();
        return value.Length is >= 2 and <= 50 && value.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '_') ? value : null;
    }

    /// <summary>Ad ve sırayı düzenler; hiçbir şey değişmiyorsa false (etkisiz tekrar).</summary>
    public Result<bool> Edit(string? nameTr, string? nameEn, int sortOrder, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var names = ValidateNames(nameTr, nameEn, sortOrder);
        if (names.IsFailure)
        {
            return names.Error;
        }

        if (names.Value.Tr == NameTr && names.Value.En == NameEn && sortOrder == SortOrder)
        {
            return false;
        }

        NameTr = names.Value.Tr;
        NameEn = names.Value.En;
        SortOrder = sortOrder;
        Touch(audit, now);
        return true;
    }

    /// <summary>Aktif/pasif yapar; zaten o durumdaysa false (etkisiz tekrar).</summary>
    public bool SetActive(bool active, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        Touch(audit, now);
        return true;
    }

    public bool SameDefinition(string? nameTr, string? nameEn, int sortOrder) =>
        (nameTr ?? string.Empty).Trim() == NameTr && (nameEn ?? string.Empty).Trim() == NameEn && sortOrder == SortOrder;

    private void Touch(AuditContext audit, DateTimeOffset now)
    {
        LastAudit = audit;
        UpdatedAt = now;
    }

    private static Result<(string Tr, string En)> ValidateNames(string? nameTr, string? nameEn, int sortOrder)
    {
        var tr = (nameTr ?? string.Empty).Trim();
        var en = (nameEn ?? string.Empty).Trim();
        return tr.Length is < 1 or > MaxNameLength || en.Length is < 1 or > MaxNameLength || sortOrder is < 0 or > MaxSortOrder
            ? ConfigurationErrors.InvalidEntryName
            : (tr, en);
    }
}
