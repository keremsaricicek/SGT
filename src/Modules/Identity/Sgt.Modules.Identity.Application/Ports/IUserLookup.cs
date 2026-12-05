using Sgt.BuildingBlocks;
using Sgt.Modules.Identity.Application.Panel;

namespace Sgt.Modules.Identity.Application.Ports;

/// <summary>Kullanıcı arama (salt okunur): ad/personel kodu öneki, (ad, kimlik) sırasıyla imleçli, filtre SQL'de; en çok <paramref name="take"/> satır (çağıran limit + 1 verir).</summary>
public interface IUserLookup
{
    Task<IReadOnlyList<UserLookupItem>> Search(TenantId tenantId, string term, UserLookupCursor? after, bool activeOnly, int take, CancellationToken ct);
}
