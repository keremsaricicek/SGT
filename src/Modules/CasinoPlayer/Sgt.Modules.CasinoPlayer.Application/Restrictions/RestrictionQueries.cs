using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Restrictions;

public sealed record ListPlayerRestrictionsQuery(TenantId TenantId, PlayerId PlayerId);

/// <summary>Bir oyuncunun kısıt geçmişi: kaldırılanlar ve süresi bitenler dahil (Spec 024 KK7).</summary>
public sealed record RestrictionHistoryView(
    Guid Id, string Type, bool Blocks, string? Note, DateTimeOffset? Until, Guid AddedBy, DateTimeOffset AddedAt,
    Guid? RemovedBy, DateTimeOffset? RemovedAt, bool IsActive);

public sealed class ListPlayerRestrictionsHandler(IPlayerRepository players, IClock clock)
    : IQueryHandler<ListPlayerRestrictionsQuery, Result<IReadOnlyList<RestrictionHistoryView>>>
{
    public async Task<Result<IReadOnlyList<RestrictionHistoryView>>> Handle(ListPlayerRestrictionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var player = await players.Get(query.TenantId, query.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var now = clock.UtcNow;
        return Result.Success<IReadOnlyList<RestrictionHistoryView>>(player.Restrictions
            .OrderByDescending(r => r.AddedAt)
            .Select(r => new RestrictionHistoryView(
                r.Id, r.Type.ToString(), r.Blocks, r.Note, r.Until, r.AddedBy.Value, r.AddedAt, r.RemovedBy?.Value, r.RemovedAt, r.IsActiveAt(now)))
            .ToList());
    }
}

public sealed record ListActiveRestrictionsQuery(TenantId TenantId, RestrictionType? Type);

/// <summary>Tenant genelinde aktif kısıt satırı; belge numarası içermez.</summary>
public sealed record ActiveRestrictionView(
    Guid PlayerId, string PlayerNumber, string FirstName, string LastName, Guid RestrictionId, string Type, string? Note, DateTimeOffset? Until, DateTimeOffset AddedAt);

public sealed class ListActiveRestrictionsHandler(IPlayerRepository players)
    : IQueryHandler<ListActiveRestrictionsQuery, IReadOnlyList<ActiveRestrictionView>>
{
    public const int MaxResults = 200;

    public async Task<IReadOnlyList<ActiveRestrictionView>> Handle(ListActiveRestrictionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await players.ListActiveRestrictions(query.TenantId, query.Type, MaxResults, ct);
    }
}
