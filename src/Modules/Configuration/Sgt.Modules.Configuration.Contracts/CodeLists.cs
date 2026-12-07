using Sgt.BuildingBlocks;

namespace Sgt.Modules.Configuration.Contracts;

/// <summary>Ortak kod listesindeki bir kayıt (sebep kodu, ödeme yöntemi, belge tipi...). Diğer modüller yalnız bunu okur.</summary>
public sealed record CodeListEntryDto(string List, string Code, string NameTr, string NameEn, int SortOrder, bool IsActive);

/// <summary>Kod listesi kaydı tanımlandı/düzenlendi/pasife alındı/yeniden açıldı; denetime düşer. Change: Defined | Edited | Deactivated | Activated.</summary>
public sealed record CodeListEntryChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    string List,
    string Code,
    string Change,
    bool IsActive) : IAuditableEvent
{
    public string Summary => $"Kod listesi {List}/{Code}: {Change}";
}

/// <summary>Modüller arası anlık okuma: bir listenin aktif kayıtları (sıralı).</summary>
public interface ICodeListQuery
{
    Task<IReadOnlyList<CodeListEntryDto>> Active(TenantId tenantId, string list, CancellationToken ct);

    /// <summary>Kod bu listede tanımlı ve aktifse true (diğer modüllerin doğrulaması için).</summary>
    Task<bool> IsActive(TenantId tenantId, string list, string code, CancellationToken ct);
}
