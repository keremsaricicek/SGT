using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

/// <summary>Fiyat (KDV dahil, brüt) ve vergi oranı doğrulaması. Vergi kuralı yoktur: oran yalnızca yapılandırılabilir bilgidir.</summary>
public static class Pricing
{
    public const decimal DefaultTaxRatePercent = 0m;

    public static Result Validate(Money price, decimal taxRatePercent)
    {
        ArgumentNullException.ThrowIfNull(price);
        if (!SupportedCurrencies.IsSupported(price.Currency))
        {
            return FbErrors.UnsupportedCurrency;
        }

        if (price.Amount <= 0 || decimal.Round(price.Amount, 2) != price.Amount)
        {
            return FbErrors.InvalidPrice;
        }

        return taxRatePercent is < 0 or > 100 || decimal.Round(taxRatePercent, 2) != taxRatePercent ? FbErrors.InvalidTaxRate : Result.Success();
    }

    /// <summary>Brüt tutarın içindeki vergi: brüt × oran / (100 + oran); 2 hane, sıfırdan uzağa.</summary>
    public static decimal TaxOf(decimal gross, decimal taxRatePercent) =>
        decimal.Round(gross * taxRatePercent / (100m + taxRatePercent), 2, MidpointRounding.AwayFromZero);
}

/// <summary>Menü ürünü (Spec 031 KK2). Fiyat/oran değişikliği denetime düşer; açık adisyon kalemleri anlık görüntü taşır.</summary>
public sealed class MenuItem
{
    private readonly List<FbChange> _pending = [];

    private MenuItem(Guid id, TenantId tenantId, string name, string category, Money price, decimal taxRatePercent, bool isActive)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Category = category;
        Price = price;
        TaxRatePercent = taxRatePercent;
        IsActive = isActive;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; }

    public string Category { get; }

    public Money Price { get; private set; }

    public decimal TaxRatePercent { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyList<FbChange> PendingChanges => _pending;

    public static Result<MenuItem> Define(
        Guid id, TenantId tenantId, string name, string category, Money price, decimal taxRatePercent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanName = (name ?? string.Empty).Trim();
        var cleanCategory = (category ?? string.Empty).Trim();
        if (cleanName.Length is 0 or > 100 || cleanCategory.Length is 0 or > 50)
        {
            return FbErrors.NameRequired;
        }

        var valid = Pricing.Validate(price, taxRatePercent);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var item = new MenuItem(id, tenantId, cleanName, cleanCategory, price, taxRatePercent, true);
        item._pending.Add(new FbChange(Guid.NewGuid(), "ItemDefined", $"{cleanName} {price.Amount} {price.Currency} %{taxRatePercent}", audit, at));
        return item;
    }

    public static MenuItem Restore(Guid id, TenantId tenantId, string name, string category, Money price, decimal taxRatePercent, bool isActive) =>
        new(id, tenantId, name, category, price, taxRatePercent, isActive);

    public Result ChangePrice(Money price, decimal taxRatePercent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var valid = Pricing.Validate(price, taxRatePercent);
        if (valid.IsFailure)
        {
            return valid;
        }

        _pending.Add(new FbChange(
            Guid.NewGuid(), "ItemPriceChanged",
            $"{Price.Amount} {Price.Currency} %{TaxRatePercent} -> {price.Amount} {price.Currency} %{taxRatePercent}", audit, at));
        Price = price;
        TaxRatePercent = taxRatePercent;
        return Result.Success();
    }

    public Result SetActive(bool active, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (active != IsActive)
        {
            IsActive = active;
            _pending.Add(new FbChange(Guid.NewGuid(), active ? "ItemActivated" : "ItemDeactivated", Name, audit, at));
        }

        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
