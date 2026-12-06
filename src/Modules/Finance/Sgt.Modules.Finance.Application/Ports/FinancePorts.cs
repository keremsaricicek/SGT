using Sgt.Modules.Finance.Application.Cage;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IShiftRepository
{
    Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct);

    /// <summary>Kasiyerin veya terminalin açık vardiyası var mı (KK1).</summary>
    Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct);

    /// <summary>İdempotency: bu anahtarla daha önce yapılmış işlem (KK5).</summary>
    Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct);

    /// <summary>Kasiyerin açık vardiyası (istemci yeniden açıldığında bağlanmak için).</summary>
    Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct);

    void Add(CashierShift shift);
}

/// <summary>Daha önce kaydedilmiş işlem ve vardiyası.</summary>
public sealed record TransactionLookup(Guid ShiftId, CageTransaction Transaction);

/// <summary>Vardiya listesi (salt okunur, SQL'de süzülür); en yeni açılıştan eskiye, imleçli. Çağıran take = limit + 1 verir.</summary>
public interface IShiftListQuery
{
    Task<IReadOnlyList<ShiftListItem>> List(TenantId tenantId, bool? open, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct);
}

public interface ICageAdjustmentRepository
{
    Task<CageAdjustmentRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct);

    void Add(CageAdjustmentRequest request);
}

/// <summary>Ana kasa (Spec 015): tesisin kasası ve işlemleri. Kasa her zaman vardır (yoksa boş döner).</summary>
public interface IVaultRepository
{
    Task<Vault> GetVault(TenantId tenantId, CancellationToken ct);

    Task<VaultOperation?> GetOperation(TenantId tenantId, Guid operationId, CancellationToken ct);

    void Add(VaultOperation operation);
}

/// <summary>Ana kasa tesis politikası (tavan, eşik); varsayılanı güvenlidir.</summary>
public interface IVaultPolicyProvider
{
    Task<VaultPolicy> Get(TenantId tenantId, CancellationToken ct);
}

/// <summary>Ana kasa okuma modeli: filtre ve sayfalama SQL'de yapılır.</summary>
public interface IVaultQuery
{
    Task<IReadOnlyList<DrawerAmount>> Stock(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<VaultOperationView>> List(TenantId tenantId, VaultOperationFilter filter, CancellationToken ct);

    /// <summary>Ana kasa bakiye satırlarını defter toplamıyla (tüm zamanlar, tutarlı okuma) karşılaştırır (Spec 019 KK3).</summary>
    Task<IReadOnlyList<VaultConsistencyLine>> Consistency(TenantId tenantId, CancellationToken ct);
}

/// <summary>Bir araç/para biriminde saklanan bakiye ile defter toplamı; fark sıfır değilse tutarsızdır.</summary>
public sealed record VaultConsistencyLine(string Instrument, string Currency, decimal Balance, decimal LedgerTotal)
{
    public decimal Difference => Balance - LedgerTotal;
}

public sealed record VaultOperationFilter(DecisionStatus? Status, VaultOperationKind? Kind, DateTimeOffset? BeforeRequestedAt, Guid? BeforeId, int Take);

public sealed record VaultLineView(string Instrument, string Currency, decimal Amount);

public sealed record VaultCountView(string Instrument, string Currency, decimal Expected, decimal Counted, decimal Variance);

public sealed record VaultOperationView(
    Guid Id,
    string Kind,
    string Status,
    Guid? ShiftId,
    IReadOnlyList<VaultLineView> Lines,
    string Note,
    DateTimeOffset RequestedAt,
    Guid RequestedBy,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    bool SecondApprovalRequired,
    IReadOnlyList<VaultCountView> CountResults,
    string? TableCode = null,
    Guid? DropSessionId = null,
    Guid? ReversesId = null,
    bool VarianceFlagged = false,
    IReadOnlyList<VaultLineView>? ExpectedLines = null);

/// <summary>Vardiya, işlem, defter satırları ve olayları tek transaction'da yazar.</summary>
public interface IFinanceUnitOfWork : IUnitOfWork
{
}
