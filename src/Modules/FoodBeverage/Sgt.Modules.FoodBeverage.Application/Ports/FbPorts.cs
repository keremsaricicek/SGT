using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Application.Ports;

public interface IOutletRepository
{
    Task<Outlet?> Get(TenantId tenantId, Guid outletId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(Outlet outlet);

    Task<IReadOnlyList<Outlet>> List(TenantId tenantId, CancellationToken ct);
}

public interface IMenuRepository
{
    Task<MenuItem?> Get(TenantId tenantId, Guid itemId, CancellationToken ct);

    void Add(MenuItem item);

    /// <summary>Kategori ve ada göre sıralı; activeOnly SQL'de süzülür.</summary>
    Task<IReadOnlyList<MenuItem>> List(TenantId tenantId, bool activeOnly, CancellationToken ct);
}

public sealed record TabPageRequest(Guid? OutletId, TabStatus? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

/// <summary>Oyuncunun F&amp;B'de comp ile kapattığı tutar (para birimi bazında).</summary>
public sealed record CompRedeemed(string Currency, decimal Amount);

public interface ITabRepository
{
    Task<Tab?> Get(TenantId tenantId, Guid tabId, CancellationToken ct);

    void Add(Tab tab);

    /// <summary>En yeniden eskiye imleçli liste; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<Tab>> List(TenantId tenantId, TabPageRequest page, CancellationToken ct);

    /// <summary>Oyuncunun comp ödemeleri toplamı; excludeTabId o adisyonu saymaz.</summary>
    Task<IReadOnlyList<CompRedeemed>> RedeemedComp(TenantId tenantId, Guid playerId, Guid? excludeTabId, CancellationToken ct);

    /// <summary>(tenant, oyuncu) için işlem boyunca süren kilit; hak okuma ile yazma arasındaki yarışı serileştirir. Commit ile bırakılır.</summary>
    Task LockPlayerComp(TenantId tenantId, Guid playerId, CancellationToken ct);
}

public interface IPaymentCorrectionRepository
{
    Task<PaymentCorrection?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Ödeme için bekleyen veya onaylanmış düzeltme var mı.</summary>
    Task<bool> HasActiveFor(TenantId tenantId, Guid paymentId, CancellationToken ct);

    void Add(PaymentCorrection correction);

    void SaveDecision(PaymentCorrection correction);

    Task<IReadOnlyList<PaymentCorrection>> ListForTab(TenantId tenantId, Guid tabId, CancellationToken ct);
}

public sealed record MovementPageRequest(Guid StockItemId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IStockRepository
{
    Task<StockItem?> GetItem(TenantId tenantId, Guid itemId, CancellationToken ct);

    void AddItem(StockItem item);

    Task<IReadOnlyList<StockItem>> ListItems(TenantId tenantId, CancellationToken ct);

    /// <summary>Movement kimliğiyle kayıtlı hareket (idempotency); yoksa null.</summary>
    Task<StockMovement?> GetMovement(TenantId tenantId, Guid movementId, CancellationToken ct);

    /// <summary>En yeniden eskiye imleçli; Take+1 satır döner.</summary>
    Task<IReadOnlyList<StockMovement>> ListMovements(TenantId tenantId, MovementPageRequest page, CancellationToken ct);

    Task<Recipe?> GetRecipe(TenantId tenantId, Guid menuItemId, CancellationToken ct);

    /// <summary>Reçeteyi (varsa eskisinin yerine) saklar.</summary>
    void SaveRecipe(Recipe recipe);
}

public interface IFbUnitOfWork : IUnitOfWork;
