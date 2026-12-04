using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

public enum StockMovementKind
{
    Receipt,
    Sale,
    CountAdjustment,
    Waste,
}

/// <summary>Stok hareketi (append-only). Quantity işaretlidir: mal kabulü +, satış/fire −, sayım farkı ±. SourceId: satışta adisyon, sayımda sayım anahtarı.</summary>
public sealed record StockMovement(
    Guid Id, Guid StockItemId, StockMovementKind Kind, decimal Quantity, Guid SourceId, string Note, AuditContext Audit, DateTimeOffset At);

/// <summary>Malzeme (Spec 032). Bakiye hareketlerin toplamıdır; eksiye yalnız satış düşümü indirebilir.</summary>
public sealed class StockItem
{
    private readonly List<StockMovement> _pending = [];
    private readonly List<FbChange> _changes = [];

    private StockItem(Guid id, TenantId tenantId, string name, string unit, decimal balance)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Unit = unit;
        Balance = balance;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; }

    public string Unit { get; }

    public decimal Balance { get; private set; }

    /// <summary>Henüz saklanmamış hareketler.</summary>
    public IReadOnlyList<StockMovement> PendingMovements => _pending;

    /// <summary>Hareket dışı adımlar (tanım).</summary>
    public IReadOnlyList<FbChange> PendingChanges => _changes;

    public static Result<StockItem> Define(Guid id, TenantId tenantId, string name, string unit, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanName = (name ?? string.Empty).Trim();
        var cleanUnit = (unit ?? string.Empty).Trim();
        if (cleanName.Length is 0 or > 100 || cleanUnit.Length is 0 or > 10)
        {
            return FbErrors.NameRequired;
        }

        var item = new StockItem(id, tenantId, cleanName, cleanUnit, 0m);
        item._changes.Add(new FbChange(Guid.NewGuid(), "ItemDefined", $"{cleanName} ({cleanUnit})", audit, at));
        return item;
    }

    public static StockItem Restore(Guid id, TenantId tenantId, string name, string unit, decimal balance) => new(id, tenantId, name, unit, balance);

    public Result Receive(Guid movementId, decimal quantity, string note, AuditContext audit, DateTimeOffset at) =>
        Apply(movementId, StockMovementKind.Receipt, quantity, Guid.Empty, note, audit, at);

    /// <summary>Satış düşümü: bakiye eksiye inebilir (bar satışı durmaz).</summary>
    public Result Consume(Guid movementId, Guid tabId, decimal quantity, AuditContext audit, DateTimeOffset at) =>
        Apply(movementId, StockMovementKind.Sale, -quantity, tabId, string.Empty, audit, at);

    public Result Waste(Guid movementId, decimal quantity, string note, AuditContext audit, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return FbErrors.NoteRequired;
        }

        return Apply(movementId, StockMovementKind.Waste, -quantity, Guid.Empty, note, audit, at);
    }

    /// <summary>Sayım: sayılan − bakiye farkı hareket olur; fark sıfırsa hareket üretmez.</summary>
    public Result Count(Guid movementId, decimal counted, AuditContext audit, DateTimeOffset at)
    {
        if (counted < 0 || decimal.Round(counted, 3) != counted)
        {
            return FbErrors.InvalidStockQuantity;
        }

        var diff = counted - Balance;
        return diff == 0m
            ? Result.Success()
            : Apply(movementId, StockMovementKind.CountAdjustment, diff, Guid.Empty, $"sayım {counted}", audit, at);
    }

    public void ClearPending()
    {
        _pending.Clear();
        _changes.Clear();
    }

    private Result Apply(Guid movementId, StockMovementKind kind, decimal signedQuantity, Guid sourceId, string note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var signOk = kind switch
        {
            StockMovementKind.Receipt => signedQuantity > 0m,
            StockMovementKind.Sale or StockMovementKind.Waste => signedQuantity < 0m,
            _ => signedQuantity != 0m,
        };
        if (!signOk || decimal.Round(signedQuantity, 3) != signedQuantity)
        {
            return FbErrors.InvalidStockQuantity;
        }

        // Yalnız satış düşümü bakiyeyi eksiye indirebilir.
        if (kind != StockMovementKind.Sale && Balance + signedQuantity < 0m)
        {
            return FbErrors.InsufficientStock;
        }

        Balance += signedQuantity;
        _pending.Add(new StockMovement(movementId, Id, kind, signedQuantity, sourceId, note?.Trim() ?? string.Empty, audit, at));
        return Result.Success();
    }
}

/// <summary>Reçete satırı: menü ürününün 1 biri için malzeme miktarı.</summary>
public sealed record RecipeLine(Guid StockItemId, decimal Quantity);

/// <summary>Menü ürününün reçetesi (Spec 032 KK2). Yeniden tanım yeni bir sürüm ekler (eski sürümler silinmez/değişmez) ve denetime düşer; güncel olan en yüksek sürümdür.</summary>
public sealed class Recipe
{
    private readonly List<FbChange> _pending = [];

    private Recipe(TenantId tenantId, Guid menuItemId, IReadOnlyList<RecipeLine> lines, AuditContext? audit, DateTimeOffset? definedAt)
    {
        TenantId = tenantId;
        MenuItemId = menuItemId;
        Lines = lines;
        Audit = audit;
        DefinedAt = definedAt;
    }

    public TenantId TenantId { get; }

    public Guid MenuItemId { get; }

    public IReadOnlyList<RecipeLine> Lines { get; }

    public IReadOnlyList<FbChange> PendingChanges => _pending;

    /// <summary>Yeni tanımın denetim bilgisi (saklanan sürüm satırlarına yazılır); geçmişten okunan reçetede null.</summary>
    public AuditContext? Audit { get; }

    public DateTimeOffset? DefinedAt { get; }

    public static Result<Recipe> Define(TenantId tenantId, Guid menuItemId, IReadOnlyList<RecipeLine> lines, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(audit);
        if (lines.Count == 0 || lines.Select(l => l.StockItemId).Distinct().Count() != lines.Count
            || lines.Any(l => l.Quantity <= 0 || decimal.Round(l.Quantity, 3) != l.Quantity))
        {
            return FbErrors.InvalidRecipe;
        }

        var recipe = new Recipe(tenantId, menuItemId, lines.ToList(), audit, at);
        recipe._pending.Add(new FbChange(Guid.NewGuid(), "RecipeDefined", $"{lines.Count} malzeme", audit, at));
        return recipe;
    }

    public static Recipe Restore(TenantId tenantId, Guid menuItemId, IReadOnlyList<RecipeLine> lines) => new(tenantId, menuItemId, lines, null, null);

    public void ClearPendingChanges() => _pending.Clear();
}
