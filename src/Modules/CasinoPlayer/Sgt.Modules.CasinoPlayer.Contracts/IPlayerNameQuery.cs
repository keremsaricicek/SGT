using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Contracts;

/// <summary>Kişisel veri minimumu: oyuncu numarası + kısa ad ("Ad S."). Soyadın yalnız baş harfi döner; belge, telefon, doğum tarihi açılmaz.</summary>
public sealed record PlayerNameDto(string PlayerNumber, string DisplayName);

public interface IPlayerNameQuery
{
    /// <summary>Aynı kiracının oyuncuları; olmayanlar sonuçta yer almaz. Tek sorgu (N+1 yok).</summary>
    Task<IReadOnlyDictionary<Guid, PlayerNameDto>> Names(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct);
}
