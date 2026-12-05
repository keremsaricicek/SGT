using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Oda tipi (Spec 041 KK1). Fiyat KDV dahil (brüt) gecelik tutardır.</summary>
public sealed class RoomType
{
    private readonly List<HotelChange> _pending = [];

    private RoomType(Guid id, TenantId tenantId, string code, string name, int maxOccupancy, Money nightlyRate, decimal taxRatePercent)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        MaxOccupancy = maxOccupancy;
        NightlyRate = nightlyRate;
        TaxRatePercent = taxRatePercent;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public int MaxOccupancy { get; }

    public Money NightlyRate { get; }

    public decimal TaxRatePercent { get; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<RoomType> Define(
        Guid id, TenantId tenantId, string code, string name, int maxOccupancy, string currency, decimal nightlyRate, decimal taxRatePercent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanCode = HotelRules.Code(code, 20);
        if (cleanCode.IsFailure)
        {
            return cleanCode.Error;
        }

        var cleanName = HotelRules.Name(name);
        if (cleanName.IsFailure)
        {
            return cleanName.Error;
        }

        var cur = HotelRules.Currency(currency);
        if (cur.IsFailure)
        {
            return cur.Error;
        }

        if (maxOccupancy is < 1 or > 10)
        {
            return HotelErrors.InvalidOccupancy;
        }

        if (!HotelRules.IsAmount(nightlyRate))
        {
            return HotelErrors.InvalidAmount;
        }

        if (!HotelRules.IsTaxRate(taxRatePercent))
        {
            return HotelErrors.InvalidTaxRate;
        }

        var type = new RoomType(id, tenantId, cleanCode.Value, cleanName.Value, maxOccupancy, Money.Of(nightlyRate, cur.Value), taxRatePercent);
        type._pending.Add(HotelChange.Of("RoomTypeDefined", $"{type.Code} {nightlyRate} {cur.Value} %{taxRatePercent}", audit, at));
        return type;
    }

    public static RoomType Restore(Guid id, TenantId tenantId, string code, string name, int maxOccupancy, Money nightlyRate, decimal taxRatePercent) =>
        new(id, tenantId, code, name, maxOccupancy, nightlyRate, taxRatePercent);

    public void ClearPendingChanges() => _pending.Clear();
}
