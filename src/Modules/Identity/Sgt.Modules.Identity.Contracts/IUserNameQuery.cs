using Sgt.BuildingBlocks;

namespace Sgt.Modules.Identity.Contracts;

/// <summary>
/// Başka modüllerin personel görünen adını okuması için (ör. oyuncunun hostu). Yalnız aynı kiracının kullanıcıları döner;
/// bilinmeyen kimlik sonuçta yer almaz. Başka kişisel veri (sicil no, yetki) açılmaz.
/// </summary>
public interface IUserNameQuery
{
    Task<IReadOnlyDictionary<Guid, string>> DisplayNames(TenantId tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}
