using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;
using Sgt.Modules.CasinoPlayer.Application.Search;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Ports;

public interface IPlayerRepository
{
    Task<Player?> Get(TenantId tenantId, PlayerId playerId, CancellationToken ct);

    /// <summary>Tenant içinde bir sonraki oyuncu sırası (KK3).</summary>
    Task<long> NextSequence(TenantId tenantId, CancellationToken ct);

    Task<bool> DocumentInUse(TenantId tenantId, DocumentType type, string number, PlayerId? except, CancellationToken ct);

    /// <summary>Aktif (iptal edilmemiş) kartın sahibi; yoksa null.</summary>
    Task<Player?> FindByActiveCard(TenantId tenantId, CardNumber number, CancellationToken ct);

    /// <summary>
    /// Hafif okuma (durum ve kart çözümü için): yalnız kimlik, numara ve kısıtlar; belge, kart, şifreli alan çözümü ve satır izleme yoktur. Olmayanlar dönmez.
    /// </summary>
    Task<IReadOnlyList<PlayerLight>> GetLight(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct);

    /// <summary>Aktif kartın sahibi, hafif okumayla; yoksa null.</summary>
    Task<PlayerLight?> FindLightByActiveCard(TenantId tenantId, CardNumber number, CancellationToken ct);

    Task<bool> CardInUse(TenantId tenantId, CardNumber number, CancellationToken ct);

    /// <summary>Oyuncu no, kart no, belge no (tam) veya ad/soyad başlangıcı (KK5).</summary>
    Task<IReadOnlyList<PlayerSummary>> Search(TenantId tenantId, string term, int take, CancellationToken ct);

    Task<IReadOnlyList<HostPlayerView>> ListByHost(TenantId tenantId, UserId hostId, int take, CancellationToken ct);

    /// <summary>Tenant'taki aktif kısıtlar (en yeni önce); type verilirse yalnız o tür.</summary>
    Task<IReadOnlyList<ActiveRestrictionView>> ListActiveRestrictions(TenantId tenantId, RestrictionType? type, int take, CancellationToken ct);

    /// <summary>Belge satırı veritabanında kalıcı olarak var mı (izlenen bellek durumuna değil, DB'ye bakar).</summary>
    Task<bool> DocumentRowExists(TenantId tenantId, Guid documentId, CancellationToken ct);

    void Add(Player player);
}

/// <summary>Kaydederken bekleyen oyuncu değişikliklerini olay olarak outbox'a yazar.</summary>
public interface IPlayerUnitOfWork : IUnitOfWork
{
}
