using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Location;

public enum LocationKind
{
    Table,
    Slot,
}

/// <summary>Oyuncunun şu anki yeri: masa kodu veya slot varlık numarası.</summary>
public sealed record PlayerLocationView(LocationKind Kind, string Place, DateTimeOffset Since);

/// <summary>Bir konum kaynağı (masa rating'i, slot oyuncu takibi). Yeni kaynak = yeni sınıf (K1).</summary>
public interface IPlayerLocationSource
{
    Task<PlayerLocationView?> CurrentLocation(TenantId tenantId, PlayerId playerId, CancellationToken ct);
}

public sealed record LocatePlayerQuery(TenantId TenantId, PlayerId PlayerId);

/// <summary>Tek oyuncunun konumu (Spec 020 KK5). Toplu/genel arama yoktur.</summary>
public sealed class LocatePlayerHandler(IPlayerRepository players, IEnumerable<IPlayerLocationSource> sources)
    : IQueryHandler<LocatePlayerQuery, Result<IReadOnlyList<PlayerLocationView>>>
{
    public async Task<Result<IReadOnlyList<PlayerLocationView>>> Handle(LocatePlayerQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await players.Get(query.TenantId, query.PlayerId, ct) is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var found = new List<PlayerLocationView>();
        foreach (var source in sources)
        {
            if (await source.CurrentLocation(query.TenantId, query.PlayerId, ct) is { } location)
            {
                found.Add(location);
            }
        }

        return Result.Success<IReadOnlyList<PlayerLocationView>>(found.OrderByDescending(l => l.Since).ToList());
    }
}
