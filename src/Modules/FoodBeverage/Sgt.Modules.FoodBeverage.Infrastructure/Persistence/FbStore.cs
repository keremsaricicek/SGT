using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Infrastructure.Persistence;

/// <summary>İstek kapsamında okunan/eklenen aggregate'ler ve ilgili satırları; UnitOfWork bunları tek işlemde yazar.</summary>
internal sealed class TrackedFb
{
    public Dictionary<Outlet, OutletRow?> Outlets { get; } = [];

    public Dictionary<MenuItem, MenuItemRow?> MenuItems { get; } = [];

    public Dictionary<Tab, TabRow?> Tabs { get; } = [];

    public Dictionary<StockItem, StockItemRow?> StockItems { get; } = [];

    public List<Recipe> Recipes { get; } = [];

    public Dictionary<PaymentCorrection, PaymentCorrectionRow?> Corrections { get; } = [];

    public Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? Transaction { get; set; }
}

internal sealed class OutletRepository(FbDbContext db, TrackedFb tracked) : IOutletRepository
{
    public async Task<Outlet?> Get(TenantId tenantId, Guid outletId, CancellationToken ct)
    {
        if (tracked.Outlets.Keys.SingleOrDefault(o => o.TenantId == tenantId && o.Id == outletId) is { } known)
        {
            return known;
        }

        var row = await db.Outlets.AsNoTracking().SingleOrDefaultAsync(o => o.TenantId == tenantId.Value && o.Id == outletId, ct);
        return row is null ? null : ToDomain(row);
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) =>
        db.Outlets.AnyAsync(o => o.TenantId == tenantId.Value && o.Code == code, ct);

    public void Add(Outlet outlet) => tracked.Outlets[outlet] = null;

    public async Task<IReadOnlyList<Outlet>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.Outlets.AsNoTracking().Where(o => o.TenantId == tenantId.Value).OrderBy(o => o.Code).ToListAsync(ct)).Select(ToDomain).ToList();

    private static Outlet ToDomain(OutletRow r) => Outlet.Restore(r.Id, new TenantId(r.TenantId), r.Code, r.Name, Enum.Parse<OutletKind>(r.Kind));
}

internal sealed class MenuRepository(FbDbContext db, TrackedFb tracked) : IMenuRepository
{
    public async Task<MenuItem?> Get(TenantId tenantId, Guid itemId, CancellationToken ct)
    {
        if (tracked.MenuItems.Keys.SingleOrDefault(i => i.TenantId == tenantId && i.Id == itemId) is { } known)
        {
            return known;
        }

        var row = await db.MenuItems.SingleOrDefaultAsync(i => i.TenantId == tenantId.Value && i.Id == itemId, ct);
        if (row is null)
        {
            return null;
        }

        var item = ToDomain(row);
        tracked.MenuItems[item] = row;
        return item;
    }

    public void Add(MenuItem item) => tracked.MenuItems[item] = null;

    public async Task<IReadOnlyList<MenuItem>> List(TenantId tenantId, bool activeOnly, CancellationToken ct)
    {
        var query = db.MenuItems.AsNoTracking().Where(i => i.TenantId == tenantId.Value);
        if (activeOnly)
        {
            query = query.Where(i => i.IsActive);
        }

        return (await query.OrderBy(i => i.Category).ThenBy(i => i.Name).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static MenuItem ToDomain(MenuItemRow r) =>
        MenuItem.Restore(r.Id, new TenantId(r.TenantId), r.Name, r.Category, Money.Of(r.Price, r.Currency), r.TaxRatePercent, r.IsActive);
}

internal sealed class TabRepository(FbDbContext db, TrackedFb tracked) : ITabRepository
{
    public async Task<Tab?> Get(TenantId tenantId, Guid tabId, CancellationToken ct)
    {
        if (tracked.Tabs.Keys.SingleOrDefault(t => t.TenantId == tenantId && t.Id == tabId) is { } known)
        {
            return known;
        }

        var row = await db.Tabs.AsSplitQuery().Include(t => t.Lines).Include(t => t.VoidRequests).Include(t => t.Payments)
            .SingleOrDefaultAsync(t => t.TenantId == tenantId.Value && t.Id == tabId, ct);
        if (row is null)
        {
            return null;
        }

        var tab = ToDomain(row);
        tracked.Tabs[tab] = row;
        return tab;
    }

    public void Add(Tab tab) => tracked.Tabs[tab] = null;

    public async Task<IReadOnlyList<Tab>> List(TenantId tenantId, TabPageRequest page, CancellationToken ct)
    {
        var query = db.Tabs.AsNoTracking().Where(t => t.TenantId == tenantId.Value);
        if (page.OutletId is { } outlet)
        {
            query = query.Where(t => t.OutletId == outlet);
        }

        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(t => t.Status == name);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(t => t.OpenedAt < at || (t.OpenedAt == at && t.Id.CompareTo(id) < 0));
        }

        var rows = await query.Include(t => t.Lines).OrderByDescending(t => t.OpenedAt).ThenByDescending(t => t.Id).Take(page.Take + 1).ToListAsync(ct);
        return rows.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<CompRedeemed>> RedeemedComp(TenantId tenantId, Guid playerId, Guid? excludeTabId, CancellationToken ct)
    {
        var comp = nameof(PaymentMethod.Comp);
        return await db.Tabs.AsNoTracking()
            .Where(t => t.TenantId == tenantId.Value)
            .SelectMany(t => t.Payments)
            .Where(p => p.Method == comp && p.PlayerId == playerId && (excludeTabId == null || p.TabId != excludeTabId)
                && !db.PaymentCorrections.Any(c => c.TenantId == p.TenantId && c.PaymentId == p.Id && c.Status == "Approved")) // onaylı ters kayıt hakkı geri açar
            .GroupBy(p => p.Currency)
            .Select(g => new CompRedeemed(g.Key, g.Sum(p => p.Amount)))
            .ToListAsync(ct);
    }

    public async Task LockPlayerComp(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"fb.comp:{tenantId.Value:N}:{playerId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    private static Tab ToDomain(TabRow r) => Tab.Restore(
        r.Id, new TenantId(r.TenantId), r.OutletId, r.Place, r.Currency, r.PlayerId, new UserId(r.OpenedBy), r.OpenedAt, Enum.Parse<TabStatus>(r.Status),
        r.ClosedAt, r.ClosedBy is { } by ? new UserId(by) : null,
        r.Lines.OrderBy(l => l.At).ThenBy(l => l.ReversesLineId != null).Select(l => new TabLine(
            l.Id, l.MenuItemId, l.Name, l.Quantity, Money.Of(l.UnitPrice, r.Currency), l.TaxRatePercent, l.ReversesLineId,
            new AuditContext(new UserId(l.AddedBy), l.Terminal, ReasonCode.Of(l.ReasonCode), l.CorrelationId), l.At)),
        r.VoidRequests.OrderBy(v => v.RequestedAt).Select(v => VoidRequest.Restore(
            v.Id, v.LineId, v.Note,
            FourEyesDecision.Restore(new UserId(v.RequestedBy), Enum.Parse<DecisionStatus>(v.Status), v.DecidedBy is { } d ? new UserId(d) : null, v.DecidedAt),
            v.RequestedAt, new AuditContext(new UserId(v.RequestedBy), v.RequestTerminal, ReasonCode.Of(v.RequestReasonCode), v.RequestCorrelationId),
            v.DecidedBy is { } who && v.DecisionTerminal is { } terminal && v.DecisionReasonCode is { } reason && v.DecisionCorrelationId is { } correlation
                ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
                : null)),
        r.Payments.Select(p => new TabPayment(p.Id, Enum.Parse<PaymentMethod>(p.Method), Money.Of(p.Amount, p.Currency), p.PlayerId, p.RoomReference)));
}

internal sealed class PaymentCorrectionRepository(FbDbContext db, TrackedFb tracked) : IPaymentCorrectionRepository
{
    public async Task<PaymentCorrection?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        if (tracked.Corrections.Keys.SingleOrDefault(c => c.TenantId == tenantId && c.Id == id) is { } known)
        {
            return known;
        }

        var row = await db.PaymentCorrections.SingleOrDefaultAsync(c => c.TenantId == tenantId.Value && c.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var correction = ToDomain(row);
        tracked.Corrections[correction] = row;
        return correction;
    }

    public Task<bool> HasActiveFor(TenantId tenantId, Guid paymentId, CancellationToken ct) =>
        db.PaymentCorrections.AsNoTracking().AnyAsync(c => c.TenantId == tenantId.Value && c.PaymentId == paymentId && (c.Status == "Pending" || c.Status == "Approved"), ct);

    public void Add(PaymentCorrection correction) => tracked.Corrections[correction] = null;

    public void SaveDecision(PaymentCorrection correction) => tracked.Corrections.TryAdd(correction, null); // Get ile okunan düzeltme zaten izlenir

    public async Task<IReadOnlyList<PaymentCorrection>> ListForTab(TenantId tenantId, Guid tabId, CancellationToken ct) =>
        (await db.PaymentCorrections.AsNoTracking().Where(c => c.TenantId == tenantId.Value && c.TabId == tabId).OrderBy(c => c.RequestedAt).ThenBy(c => c.Id).ToListAsync(ct))
        .Select(ToDomain).ToList();

    private static PaymentCorrection ToDomain(PaymentCorrectionRow r) => PaymentCorrection.Restore(
        r.Id, new TenantId(r.TenantId), r.TabId,
        new TabPayment(r.PaymentId, Enum.Parse<PaymentMethod>(r.Method), Money.Of(r.Amount, r.Currency), r.PlayerId, null), r.Note,
        FourEyesDecision.Restore(new UserId(r.RequestedBy), Enum.Parse<DecisionStatus>(r.Status), r.DecidedBy is { } d ? new UserId(d) : null, r.DecidedAt),
        r.RequestedAt, new AuditContext(new UserId(r.RequestedBy), r.RequestTerminal, ReasonCode.Of(r.RequestReasonCode), r.RequestCorrelationId),
        r.DecidedBy is { } who && r.DecisionTerminal is { } terminal && r.DecisionReasonCode is { } reason && r.DecisionCorrelationId is { } correlation
            ? new AuditContext(new UserId(who), terminal, ReasonCode.Of(reason), correlation)
            : null);
}

internal sealed class StockRepository(FbDbContext db, TrackedFb tracked) : IStockRepository
{
    public async Task<StockItem?> GetItem(TenantId tenantId, Guid itemId, CancellationToken ct)
    {
        if (tracked.StockItems.Keys.SingleOrDefault(i => i.TenantId == tenantId && i.Id == itemId) is { } known)
        {
            return known;
        }

        var row = await db.StockItems.SingleOrDefaultAsync(i => i.TenantId == tenantId.Value && i.Id == itemId, ct);
        if (row is null)
        {
            return null;
        }

        var item = StockItem.Restore(row.Id, tenantId, row.Name, row.Unit, row.Balance);
        tracked.StockItems[item] = row;
        return item;
    }

    public void AddItem(StockItem item) => tracked.StockItems[item] = null;

    public async Task<IReadOnlyList<StockItem>> ListItems(TenantId tenantId, CancellationToken ct) =>
        (await db.StockItems.AsNoTracking().Where(i => i.TenantId == tenantId.Value).OrderBy(i => i.Name).ToListAsync(ct))
        .Select(r => StockItem.Restore(r.Id, tenantId, r.Name, r.Unit, r.Balance)).ToList();

    public async Task<StockMovement?> GetMovement(TenantId tenantId, Guid movementId, CancellationToken ct)
    {
        var m = await db.StockMovements.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenantId.Value && x.Id == movementId, ct);
        return m is null ? null : ToDomain(m);
    }

    public async Task<IReadOnlyList<StockMovement>> ListMovements(TenantId tenantId, MovementPageRequest page, CancellationToken ct)
    {
        var query = db.StockMovements.AsNoTracking().Where(m => m.TenantId == tenantId.Value && m.StockItemId == page.StockItemId);
        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(m => m.At < at || (m.At == at && m.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(m => m.At).ThenByDescending(m => m.Id).Take(page.Take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    public async Task<Recipe?> GetRecipe(TenantId tenantId, Guid menuItemId, CancellationToken ct)
    {
        if (tracked.Recipes.Find(r => r.TenantId == tenantId && r.MenuItemId == menuItemId) is { } known)
        {
            return known;
        }

        // Güncel reçete = en yüksek sürüm; eski sürümler tarihçe olarak kalır.
        var rows = await db.RecipeLines.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.MenuItemId == menuItemId
                && r.Version == db.RecipeLines.Where(o => o.TenantId == r.TenantId && o.MenuItemId == r.MenuItemId).Max(o => o.Version))
            .ToListAsync(ct);
        return rows.Count == 0 ? null : Recipe.Restore(tenantId, menuItemId, rows.Select(r => new RecipeLine(r.StockItemId, r.Quantity)).ToList());
    }

    public void SaveRecipe(Recipe recipe) => tracked.Recipes.Add(recipe);

    private static StockMovement ToDomain(StockMovementRow m) => new(
        m.Id, m.StockItemId, Enum.Parse<StockMovementKind>(m.Kind), m.Quantity, m.SourceId, m.Note,
        new AuditContext(new UserId(m.ActorId), m.Terminal, ReasonCode.Of(m.ReasonCode), m.CorrelationId), m.At);
}

internal sealed class FbUnitOfWork(FbDbContext db, TrackedFb tracked, IntegrationEventSerializer serializer) : IFbUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        foreach (var (outlet, _) in tracked.Outlets.Where(kv => kv.Value is null).ToList())
        {
            db.Outlets.Add(new OutletRow { TenantId = outlet.TenantId.Value, Id = outlet.Id, Code = outlet.Code, Name = outlet.Name, Kind = outlet.Kind.ToString() });
            PublishMenu(outlet.TenantId, outlet.Id, outlet.PendingChanges);
            outlet.ClearPendingChanges();
        }

        tracked.Outlets.Clear();

        foreach (var (item, existing) in tracked.MenuItems.ToList())
        {
            var row = existing ?? db.MenuItems.Add(new MenuItemRow { TenantId = item.TenantId.Value, Id = item.Id }).Entity;
            tracked.MenuItems[item] = row;
            (row.Name, row.Category, row.Currency, row.Price, row.TaxRatePercent, row.IsActive) =
                (item.Name, item.Category, item.Price.Currency, item.Price.Amount, item.TaxRatePercent, item.IsActive);
            PublishMenu(item.TenantId, item.Id, item.PendingChanges);
            item.ClearPendingChanges();
        }

        foreach (var (tab, existing) in tracked.Tabs.ToList())
        {
            SyncTab(tab, existing);
        }

        foreach (var (correction, existing) in tracked.Corrections.ToList())
        {
            SyncCorrection(correction, existing);
        }

        tracked.Corrections.Clear();

        foreach (var (item, existing) in tracked.StockItems.ToList())
        {
            SyncStock(item, existing);
        }

        foreach (var recipe in tracked.Recipes.ToList())
        {
            await SyncRecipe(recipe, ct);
        }

        tracked.Recipes.Clear();

        try
        {
            await db.SaveChangesAsync(ct);
            if (tracked.Transaction is { } transaction)
            {
                await transaction.CommitAsync(ct);
                await transaction.DisposeAsync();
                tracked.Transaction = null;
            }
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Adisyon veya stok aynı anda değişti; tekrar deneyin.", e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda oluşturuldu; tekrar deneyin.", e);
        }
    }

    /// <summary>Düzeltme talebi/kararı: satır yazılır, denetim olayı yayımlanır; onayda ters kayıt olayı (muhasebe) eklenir. Adisyon satırı güncellenmez.</summary>
    private void SyncCorrection(PaymentCorrection c, PaymentCorrectionRow? existing)
    {
        var row = existing ?? db.PaymentCorrections.Add(new PaymentCorrectionRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, TabId = c.TabId, PaymentId = c.PaymentId, Method = c.Payment.Method.ToString(), Currency = c.Payment.Amount.Currency,
            Amount = c.Payment.Amount.Amount, PlayerId = c.Payment.PlayerId, Note = c.Note, RequestedBy = c.Decision.RequestedBy.Value, RequestedAt = c.RequestedAt,
            RequestTerminal = c.RequestAudit.Terminal, RequestReasonCode = c.RequestAudit.Reason.Value, RequestCorrelationId = c.RequestAudit.CorrelationId,
        }).Entity;
        var wasPending = existing is null || existing.Status == nameof(DecisionStatus.Pending) || existing.Status.Length == 0;
        row.Status = c.Decision.Status.ToString();
        row.DecidedBy = c.Decision.DecidedBy?.Value;
        row.DecidedAt = c.Decision.DecidedAt;
        (row.DecisionTerminal, row.DecisionReasonCode, row.DecisionCorrelationId) = (c.DecisionAudit?.Terminal, c.DecisionAudit?.Reason.Value, c.DecisionAudit?.CorrelationId);
        if (existing is null)
        {
            Add(new FbTabChangedV1(Guid.NewGuid(), c.RequestAudit.CorrelationId, c.RequestedAt, c.TenantId, c.RequestAudit, c.TabId, "PaymentCorrectionRequested", $"{c.Id} ödeme {c.PaymentId}"));
            return;
        }

        if (!wasPending || c.DecisionAudit is not { } audit || c.Decision.DecidedAt is not { } at)
        {
            return;
        }

        var approved = c.Decision.Status == DecisionStatus.Approved;
        Add(new FbTabChangedV1(Guid.NewGuid(), audit.CorrelationId, at, c.TenantId, audit, c.TabId, approved ? "PaymentCorrectionApproved" : "PaymentCorrectionRejected", $"{c.Id} ödeme {c.PaymentId}"));
        if (approved)
        {
            Add(new FbPaymentCorrectedV1(
                Guid.NewGuid(), audit.CorrelationId, at, c.TenantId, audit, c.TabId, c.PaymentId, c.Id, c.Payment.Method.ToString(), c.Payment.PlayerId, c.Payment.Amount.Currency,
                c.Payment.Amount.Amount));
        }
    }

    private void SyncTab(Tab tab, TabRow? existing)
    {
        var row = existing ?? db.Tabs.Add(new TabRow { TenantId = tab.TenantId.Value, Id = tab.Id, OutletId = tab.OutletId, Currency = tab.Currency, PlayerId = tab.PlayerId, OpenedBy = tab.OpenedBy.Value, OpenedAt = tab.OpenedAt }).Entity;
        tracked.Tabs[tab] = row;
        var changed = tab.PendingChanges.Count > 0;
        row.Place = tab.Place;
        row.Status = tab.Status.ToString();
        row.ClosedAt = tab.ClosedAt;
        row.ClosedBy = tab.ClosedBy?.Value;
        if (changed)
        {
            row.Touch++;
        }

        var lines = row.Lines.Select(l => l.Id).ToHashSet();
        row.Lines.AddRange(tab.Lines.Where(l => !lines.Contains(l.Id)).Select(l => new TabLineRow
        {
            TenantId = tab.TenantId.Value, Id = l.Id, TabId = tab.Id, MenuItemId = l.MenuItemId, Name = l.Name, Quantity = l.Quantity, UnitPrice = l.UnitPrice.Amount,
            TaxRatePercent = l.TaxRatePercent, ReversesLineId = l.ReversesLineId, AddedBy = l.AddedBy.Value, At = l.At,
            Terminal = l.Audit.Terminal, ReasonCode = l.Audit.Reason.Value, CorrelationId = l.Audit.CorrelationId,
        }));

        foreach (var v in tab.VoidRequests)
        {
            var vr = row.VoidRequests.Find(x => x.Id == v.Id);
            if (vr is null)
            {
                row.VoidRequests.Add(new VoidRequestRow
                {
                    TenantId = tab.TenantId.Value, Id = v.Id, TabId = tab.Id, LineId = v.LineId, Note = v.Note, RequestedBy = v.Decision.RequestedBy.Value, RequestedAt = v.RequestedAt,
                    Status = v.Decision.Status.ToString(), DecidedBy = v.Decision.DecidedBy?.Value, DecidedAt = v.Decision.DecidedAt,
                    RequestTerminal = v.RequestAudit.Terminal, RequestReasonCode = v.RequestAudit.Reason.Value, RequestCorrelationId = v.RequestAudit.CorrelationId,
                });
            }
            else
            {
                (vr.Status, vr.DecidedBy, vr.DecidedAt) = (v.Decision.Status.ToString(), v.Decision.DecidedBy?.Value, v.Decision.DecidedAt);
                (vr.DecisionTerminal, vr.DecisionReasonCode, vr.DecisionCorrelationId) = (v.DecisionAudit?.Terminal, v.DecisionAudit?.Reason.Value, v.DecisionAudit?.CorrelationId);
            }
        }

        var paid = row.Payments.Select(p => p.Id).ToHashSet();
        row.Payments.AddRange(tab.Payments.Where(p => !paid.Contains(p.Id)).Select(p => new TabPaymentRow
        {
            TenantId = tab.TenantId.Value, Id = p.Id, TabId = tab.Id, Method = p.Method.ToString(), Currency = p.Amount.Currency, Amount = p.Amount.Amount,
            PlayerId = p.PlayerId, RoomReference = p.RoomReference,
        }));

        foreach (var c in tab.PendingChanges)
        {
            Add(new FbTabChangedV1(c.Id, c.Audit.CorrelationId, c.At, tab.TenantId, c.Audit, tab.Id, c.Kind, c.Detail));
            if (c.Kind == "Closed")
            {
                PublishPayments(tab, c);
            }
        }

        tab.ClearPendingChanges();
    }

    private void PublishPayments(Tab tab, FbChange c)
    {
        foreach (var p in tab.Payments)
        {
            switch (p.Method)
            {
                case PaymentMethod.Cash:
                    Add(new FbCashReceivedV1(Guid.NewGuid(), c.Audit.CorrelationId, c.At, tab.TenantId, c.Audit, tab.Id, p.Id, p.Amount.Currency, p.Amount.Amount));
                    break;
                case PaymentMethod.Comp:
                    Add(new FbCompRedeemedV1(Guid.NewGuid(), c.Audit.CorrelationId, c.At, tab.TenantId, c.Audit, tab.Id, p.Id, p.PlayerId!.Value, p.Amount.Currency, p.Amount.Amount));
                    break;
                default:
                    Add(new FbRoomChargeRequestedV1(Guid.NewGuid(), c.Audit.CorrelationId, c.At, tab.TenantId, c.Audit, tab.Id, p.Id, p.RoomReference!, p.Amount.Currency, p.Amount.Amount));
                    break;
            }
        }
    }

    private void SyncStock(StockItem item, StockItemRow? existing)
    {
        var row = existing ?? db.StockItems.Add(new StockItemRow { TenantId = item.TenantId.Value, Id = item.Id, Name = item.Name, Unit = item.Unit }).Entity;
        tracked.StockItems[item] = row;
        row.Balance = item.Balance;
        row.MovementCount += item.PendingMovements.Count;
        foreach (var m in item.PendingMovements)
        {
            row.Movements.Add(new StockMovementRow
            {
                TenantId = item.TenantId.Value, Id = m.Id, StockItemId = item.Id, Kind = m.Kind.ToString(), Quantity = m.Quantity, SourceId = m.SourceId, Note = m.Note,
                ActorId = m.Audit.Actor.Value, Terminal = m.Audit.Terminal, ReasonCode = m.Audit.Reason.Value, CorrelationId = m.Audit.CorrelationId, At = m.At,
            });
            Add(new FbStockChangedV1(Guid.NewGuid(), m.Audit.CorrelationId, m.At, item.TenantId, m.Audit, item.Id, m.Kind.ToString(), m.Quantity, m.Note));
        }

        foreach (var c in item.PendingChanges)
        {
            Add(new FbStockChangedV1(c.Id, c.Audit.CorrelationId, c.At, item.TenantId, c.Audit, item.Id, c.Kind, 0m, c.Detail));
        }

        item.ClearPending();
    }

    private async Task SyncRecipe(Recipe recipe, CancellationToken ct)
    {
        var tenant = recipe.TenantId.Value;
        var audit = recipe.Audit ?? throw new InvalidOperationException("Yeni reçete denetim bilgisiyle tanımlanmalı.");
        var at = recipe.DefinedAt ?? throw new InvalidOperationException("Yeni reçete zamanıyla tanımlanmalı.");
        var version = (await db.RecipeLines.Where(r => r.TenantId == tenant && r.MenuItemId == recipe.MenuItemId).MaxAsync(r => (int?)r.Version, ct) ?? 0) + 1;
        db.RecipeLines.AddRange(recipe.Lines.Select(l => new RecipeLineRow
        {
            TenantId = tenant, MenuItemId = recipe.MenuItemId, Version = version, StockItemId = l.StockItemId, Quantity = l.Quantity,
            DefinedBy = audit.Actor.Value, DefinedAt = at, Terminal = audit.Terminal, ReasonCode = audit.Reason.Value, CorrelationId = audit.CorrelationId,
        }));
        foreach (var c in recipe.PendingChanges)
        {
            Add(new FbStockChangedV1(c.Id, c.Audit.CorrelationId, c.At, recipe.TenantId, c.Audit, recipe.MenuItemId, c.Kind, 0m, $"{c.Detail}, sürüm {version}"));
        }

        recipe.ClearPendingChanges();
    }

    private void PublishMenu(TenantId tenantId, Guid subjectId, IReadOnlyList<FbChange> changes)
    {
        foreach (var c in changes)
        {
            Add(new FbMenuChangedV1(c.Id, c.Audit.CorrelationId, c.At, tenantId, c.Audit, subjectId, c.Kind, c.Detail));
        }
    }

    private void Add(IIntegrationEvent e) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(e));
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<FbDbContext>
{
    public FbDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FbDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", FbDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
