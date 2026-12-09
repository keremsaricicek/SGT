using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.FoodBeverage.Tests;

internal static class T
{
    public static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    public static AuditContext Audit(UserId? actor = null) => new(actor ?? UserId.New(), "POS-1", ReasonCode.Of("FB"), Guid.NewGuid());
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset UtcNow => T.Now;
}

internal sealed class FakeUnitOfWork : IFbUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeOutlets : IOutletRepository
{
    public Dictionary<Guid, Outlet> Items { get; } = [];

    public Task<Outlet?> Get(TenantId tenantId, Guid outletId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(outletId));

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Items.Values.Any(o => o.Code == code));

    public void Add(Outlet outlet) => Items[outlet.Id] = outlet;

    public Task<IReadOnlyList<Outlet>> List(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Outlet>>(Items.Values.ToList());
}

internal sealed class FakeMenu : IMenuRepository
{
    public Dictionary<Guid, MenuItem> Items { get; } = [];

    public Task<MenuItem?> Get(TenantId tenantId, Guid itemId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(itemId));

    public void Add(MenuItem item) => Items[item.Id] = item;

    public Task<IReadOnlyList<MenuItem>> List(TenantId tenantId, bool activeOnly, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MenuItem>>(Items.Values.Where(i => !activeOnly || i.IsActive).ToList());
}

internal sealed class FakeTabs : ITabRepository
{
    public Dictionary<Guid, Tab> Items { get; } = [];

    public List<Guid> Locked { get; } = [];

    public Task<Tab?> Get(TenantId tenantId, Guid tabId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(tabId));

    public void Add(Tab tab) => Items[tab.Id] = tab;

    public Task<IReadOnlyList<Tab>> List(TenantId tenantId, TabPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Tab>>(Items.Values.OrderByDescending(t => t.OpenedAt).Take(page.Take + 1).ToList());

    public Task<IReadOnlyList<CompRedeemed>> RedeemedComp(TenantId tenantId, Guid playerId, Guid? excludeTabId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CompRedeemed>>(Items.Values
            .Where(t => t.Id != excludeTabId)
            .SelectMany(t => t.Payments)
            .Where(p => p is { Method: PaymentMethod.Comp } && p.PlayerId == playerId)
            .GroupBy(p => p.Amount.Currency)
            .Select(g => new CompRedeemed(g.Key, g.Sum(p => p.Amount.Amount)))
            .ToList());

    public Task LockPlayerComp(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        Locked.Add(playerId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeStock : IStockRepository
{
    public Dictionary<Guid, StockItem> Items { get; } = [];

    public List<StockMovement> Movements { get; } = [];

    public Dictionary<Guid, Recipe> Recipes { get; } = [];

    public Task<StockItem?> GetItem(TenantId tenantId, Guid itemId, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(itemId));

    public void AddItem(StockItem item) => Items[item.Id] = item;

    public Task<IReadOnlyList<StockItem>> ListItems(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<StockItem>>(Items.Values.ToList());

    public Task<StockMovement?> GetMovement(TenantId tenantId, Guid movementId, CancellationToken ct) =>
        Task.FromResult(Movements.Concat(Items.Values.SelectMany(i => i.PendingMovements)).FirstOrDefault(m => m.Id == movementId));

    public Task<IReadOnlyList<StockMovement>> ListMovements(TenantId tenantId, MovementPageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StockMovement>>(Movements.Where(m => m.StockItemId == page.StockItemId).Take(page.Take + 1).ToList());

    public Task<Recipe?> GetRecipe(TenantId tenantId, Guid menuItemId, CancellationToken ct) => Task.FromResult(Recipes.GetValueOrDefault(menuItemId));

    public void SaveRecipe(Recipe recipe) => Recipes[recipe.MenuItemId] = recipe;
}

internal sealed class FakePlayers : IPlayerStatusQuery
{
    public HashSet<Guid> Restricted { get; } = [];

    public HashSet<Guid> Missing { get; } = [];

    public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        Task.FromResult<PlayerStatusDto?>(Missing.Contains(playerId) ? null : new PlayerStatusDto(playerId, "P000001", Restricted.Contains(playerId)));
}

internal sealed class FakeComps : IPlayerCompQuery
{
    public Dictionary<(Guid Player, string Currency), decimal> Granted { get; } = [];

    public Task<IReadOnlyList<PlayerCompTotal>> EffectiveFoodComp(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PlayerCompTotal>>(Granted.Where(g => g.Key.Player == playerId).Select(g => new PlayerCompTotal(g.Key.Currency, g.Value)).ToList());
}

internal sealed class FakeCorrections : IPaymentCorrectionRepository
{
    public Dictionary<Guid, PaymentCorrection> Items { get; } = [];

    public Task<PaymentCorrection?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

    public Task<bool> HasActiveFor(TenantId tenantId, Guid paymentId, CancellationToken ct) =>
        Task.FromResult(Items.Values.Any(c => c.PaymentId == paymentId && c.Decision.Status != DecisionStatus.Rejected));

    public void Add(PaymentCorrection correction) => Items[correction.Id] = correction;

    public void SaveDecision(PaymentCorrection correction) => Items[correction.Id] = correction;

    public Task<IReadOnlyList<PaymentCorrection>> ListForTab(TenantId tenantId, Guid tabId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PaymentCorrection>>(Items.Values.Where(c => c.TabId == tabId).ToList());
}
