using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Ports;

public interface IFolioRepository
{
    Task<Folio?> Get(TenantId tenantId, Guid folioId, CancellationToken ct);

    void Add(Folio folio);

    /// <summary>Konaklamanın tüm folioları (pencere sırasıyla); izlenen örnekler yeniden kullanılır.</summary>
    Task<IReadOnlyList<Folio>> ListByReservation(TenantId tenantId, Guid reservationId, CancellationToken ct);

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

public interface IInvoiceRepository
{
    Task<Invoice?> Get(TenantId tenantId, Guid invoiceId, CancellationToken ct);

    /// <summary>Folio için (fatura) veya ödeme satırı için (makbuz) kesilmiş belge; yoksa null.</summary>
    Task<Invoice?> FindFor(TenantId tenantId, InvoiceKind kind, Guid folioId, Guid? paymentEntryId, CancellationToken ct);

    void Add(Invoice invoice);

    /// <summary>En yeniden eskiye imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<Invoice>> List(TenantId tenantId, Guid? folioId, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct);
}

/// <summary>Boşluksuz numara sayacı: sayaç satırı işlem içinde kilitlenip artırılır; işlem geri alınırsa numara boşa çıkmaz.</summary>
public interface IInvoiceNumbering
{
    Task<long> Next(TenantId tenantId, string series, CancellationToken ct);
}

public interface ICityLedgerRepository
{
    Task<CityLedgerAccount?> Get(TenantId tenantId, Guid accountId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(CityLedgerAccount account);

    /// <summary>Kodla sıralı hesaplar ve bakiyeleri (SQL toplamı; defter belleğe yüklenmez).</summary>
    Task<IReadOnlyList<(Guid Id, string Code, string Name, string Currency, decimal Balance)>> ListWithBalance(TenantId tenantId, CancellationToken ct);

    /// <summary>Hesabın son satırları (en yeniden eskiye, en çok take).</summary>
    Task<IReadOnlyList<CityLedgerEntry>> RecentEntries(TenantId tenantId, Guid accountId, int take, CancellationToken ct);
}
