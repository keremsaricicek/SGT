using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Ports;

public interface IHandpayRepository
{
    Task<Handpay?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Durum süzgeci SQL'de, sayfa sınırı sorguda (yeniden eskiye).</summary>
    Task<IReadOnlyList<Handpay>> List(TenantId tenantId, HandpayStatus? status, int take, CancellationToken ct);

    void Add(Handpay handpay);

    /// <summary>Okunmuş kaydın karar ve ödeme alanlarını yazar.</summary>
    void Update(Handpay handpay);
}

/// <summary>Satır + onaylı ters kaydı var mı.</summary>
public sealed record DropCountEntry(SlotDropCount Count, bool IsReversed);

public interface IDropCountRepository
{
    Task<SlotDropCount?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Makinenin ters kaydı onaylanmamış son sayımının sayaç drop'u (yoksa null).</summary>
    Task<decimal?> LatestValidMeterDrop(TenantId tenantId, Guid machineId, CancellationToken ct);

    Task<IReadOnlyList<DropCountEntry>> List(TenantId tenantId, Guid? machineId, int take, CancellationToken ct);

    void Add(SlotDropCount count);

    Task<DropCountReversal?> GetReversal(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Sayım için reddedilmemiş (bekleyen veya onaylı) ters kayıt isteği var mı.</summary>
    Task<bool> HasActiveReversal(TenantId tenantId, Guid countId, CancellationToken ct);

    Task<IReadOnlyList<DropCountReversal>> ListPendingReversals(TenantId tenantId, int take, CancellationToken ct);

    void AddReversal(DropCountReversal reversal);

    void UpdateReversal(DropCountReversal reversal);
}

public interface ISlotSessionRepository
{
    Task<SlotSession?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<bool> MachineHasOpen(TenantId tenantId, Guid machineId, CancellationToken ct);

    Task<bool> PlayerHasOpen(TenantId tenantId, Guid playerId, CancellationToken ct);

    Task<IReadOnlyList<SlotSession>> List(TenantId tenantId, bool openOnly, Guid? playerId, int take, CancellationToken ct);

    void Add(SlotSession session);

    void Update(SlotSession session);
}

public sealed record VendorMachineMap(TenantId TenantId, string Source, string VendorMachineId, string AssetNumber, AuditContext Audit, DateTimeOffset MappedAt);

public interface IVendorMapRepository
{
    Task<VendorMachineMap?> Get(TenantId tenantId, string source, string vendorMachineId, CancellationToken ct);

    Task<IReadOnlyList<VendorMachineMap>> List(TenantId tenantId, string source, int take, CancellationToken ct);

    /// <summary>Ekler ya da asset numarasını günceller (yapılandırma; değişiklik denetim olayıyla izlenir).</summary>
    void Upsert(VendorMachineMap map, bool exists);
}

/// <summary>Kaynaktan alınmış okuma referansları (idempotency; append-only).</summary>
public interface ISourceIngestLog
{
    Task<bool> Exists(TenantId tenantId, string source, string reference, CancellationToken ct);

    void Add(TenantId tenantId, string source, string reference, DateTimeOffset at);
}

/// <summary>Para birimi + durum (+ süresi geçti mi) kırılımında bilet sayısı ve toplamı; SQL'de gruplanır.</summary>
public sealed record TitoSummaryRow(string Currency, TitoStatus Status, bool Overdue, long Count, decimal Amount);

public interface ITitoRepository
{
    Task<TitoTicket?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<TitoTicket?> GetByValidation(TenantId tenantId, string validationNumber, CancellationToken ct);

    /// <summary>Durum süzgeci SQL'de, sayfa sınırı sorguda (yeniden eskiye).</summary>
    Task<IReadOnlyList<TitoTicket>> List(TenantId tenantId, TitoStatus? status, int take, CancellationToken ct);

    /// <summary>Süresi geçmiş Issued biletler (en eskiden), en çok <paramref name="take"/>.</summary>
    Task<IReadOnlyList<TitoTicket>> ListDueForExpiry(TenantId tenantId, DateTimeOffset now, int take, CancellationToken ct);

    /// <summary>Basım zamanı [from, to) aralığındaki biletlerin özeti (tutarlı okuma).</summary>
    Task<IReadOnlyList<TitoSummaryRow>> Summarize(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken ct);

    void Add(TitoTicket ticket);

    /// <summary>Okunmuş (izlenen) kaydın durum alanlarını yazar.</summary>
    void Update(TitoTicket ticket);
}
