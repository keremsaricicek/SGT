using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Identity.Application.Panel;
using Sgt.Modules.Identity.Application.Ports;
using Sgt.Modules.Identity.Domain;

namespace Sgt.Modules.Identity.Infrastructure.Persistence;

internal sealed class UserAccessRepository(IdentityDbContext db, TrackedAggregates tracked) : IUserAccessRepository
{
    public async Task<UserAccess?> Get(TenantId tenantId, UserId userId, CancellationToken ct)
    {
        var row = await db.Users.SingleOrDefaultAsync(u => u.TenantId == tenantId.Value && u.UserId == userId.Value, ct);
        if (row is null)
        {
            return null;
        }

        var user = row.ToDomain();
        tracked.Users.Add(user);
        return user;
    }

    public async Task<IReadOnlyList<UserAccess>> List(TenantId tenantId, CancellationToken ct)
    {
        var rows = await db.Users.AsNoTracking().Where(u => u.TenantId == tenantId.Value).ToListAsync(ct);
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public Task<bool> EmployeeCodeExists(TenantId tenantId, string employeeCode, CancellationToken ct)
    {
        var normalized = employeeCode.Trim().ToUpperInvariant();
        return db.Users.AnyAsync(u => u.TenantId == tenantId.Value && u.EmployeeCode == normalized, ct);
    }

    public Task<int> CountActiveSuperAdmins(TenantId tenantId, CancellationToken ct) =>
        db.Users.CountAsync(u => u.TenantId == tenantId.Value && u.IsSuperAdmin && u.IsActive, ct);

    public void Add(UserAccess userAccess) => tracked.Users.Add(userAccess);
}

internal sealed class UserLookup(IdentityDbContext db) : IUserLookup
{
    public async Task<IReadOnlyList<UserLookupItem>> Search(TenantId tenantId, string term, UserLookupCursor? after, bool activeOnly, int take, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking().Where(u => u.TenantId == tenantId.Value);
        if (activeOnly)
        {
            query = query.Where(u => u.IsActive);
        }

        if (term.Length > 0)
        {
            var pattern = Escape(term) + "%";
            query = query.Where(u => EF.Functions.ILike(u.DisplayName, pattern, "\\") || EF.Functions.ILike(u.EmployeeCode, pattern, "\\"));
        }

        if (after is { } c)
        {
            query = query.Where(u => u.DisplayName.CompareTo(c.Name) > 0 || (u.DisplayName == c.Name && u.UserId.CompareTo(c.Id) > 0));
        }

        return await query.OrderBy(u => u.DisplayName).ThenBy(u => u.UserId).Take(take)
            .Select(u => new UserLookupItem(u.UserId, u.DisplayName, u.EmployeeCode, u.IsActive)).ToListAsync(ct);
    }

    private static string Escape(string term) => term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
