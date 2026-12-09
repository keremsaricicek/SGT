using Sgt.BuildingBlocks;
using Sgt.Modules.Identity.Application.Ports;

namespace Sgt.Modules.Identity.Application.Panel;

/// <summary>Seçici için kullanıcı arama: Term ad veya personel kodunun başlangıcıdır (boşsa hepsi); imleç (AfterName, AfterId) = son görülen satır.</summary>
public sealed record LookupUsersQuery(TenantId TenantId, string? Term, string? AfterName, Guid? AfterId, bool ActiveOnly, int Take);

/// <summary>Yalnız kimlik, ad ve personel kodu döner (yetki/rol bilgisi yok).</summary>
public sealed record UserLookupItem(Guid UserId, string DisplayName, string EmployeeCode, bool IsActive);

public sealed record UserLookupPage(IReadOnlyList<UserLookupItem> Items, string? NextAfterName, Guid? NextAfterId);

public sealed record UserLookupCursor(string Name, Guid Id);

public sealed class LookupUsersHandler(IUserLookup lookup) : IQueryHandler<LookupUsersQuery, UserLookupPage>
{
    public const int MaxTake = 100;

    public const int MaxTermLength = 100;

    public async Task<UserLookupPage> Handle(LookupUsersQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take <= 0 ? 50 : query.Take, 1, MaxTake);
        var term = (query.Term ?? string.Empty).Trim();
        if (term.Length > MaxTermLength)
        {
            term = term[..MaxTermLength];
        }

        UserLookupCursor? after = query.AfterName is not null && query.AfterId is { } id ? new UserLookupCursor(query.AfterName, id) : null;
        var rows = await lookup.Search(query.TenantId, term, after, query.ActiveOnly, take + 1, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new UserLookupPage(page, more ? page[^1].DisplayName : null, more ? page[^1].UserId : null);
    }
}
