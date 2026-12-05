using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Ports;

public interface IFolioRepository
{
    Task<Folio?> Get(TenantId tenantId, Guid folioId, CancellationToken ct);

    void Add(Folio folio);

    /// <summary>Kaynağa (ör. F&amp;B ödeme kimliği, hizmet rezervasyonu) bağlı kalemin bulunduğu folio kimliği; yoksa null.</summary>
    Task<Guid?> FolioOfSource(TenantId tenantId, Guid sourceId, CancellationToken ct);

}

public interface ITaxSettingsRepository
{
    /// <summary>Son onaylanan varsayılan vergi oranı; hiç yoksa 0.</summary>
    Task<decimal> CurrentDefault(TenantId tenantId, CancellationToken ct);

    Task<TaxRateProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct);

    void Add(TaxRateProposal proposal);

    /// <summary>En yeniden eskiye; <paramref name="before"/> verilirse yalnız ondan eskiler; en çok <paramref name="take"/> satır (çağıran limit + 1 verir).</summary>
    Task<IReadOnlyList<TaxRateProposal>> ListProposals(TenantId tenantId, DateTimeOffset? before, Guid? beforeId, int take, CancellationToken ct);
}

/// <summary>Oda comp hakkı kuralı (Spec 044 KK4): oyuncu var ve kısıtlı değil, kalan hak yeterli; oyuncu başına kilit.</summary>
public interface IRoomCompGuard
{
    Task<Result> Check(TenantId tenantId, Guid playerId, Money amount, CancellationToken ct);
}
