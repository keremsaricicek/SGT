using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Identity.Contracts;

namespace Sgt.Modules.Identity.Infrastructure.Persistence;

internal sealed class UserNameQuery(IdentityDbContext db) : IUserNameQuery
{
    public async Task<IReadOnlyDictionary<Guid, string>> DisplayNames(TenantId tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var ids = userIds.Distinct().ToList();
        return await db.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId.Value && ids.Contains(u.UserId))
            .ToDictionaryAsync(u => u.UserId, u => u.DisplayName, ct);
    }
}
