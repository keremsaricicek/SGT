using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Paket bileşeni (Spec 073): gecelik brüt tutar ve vergi oranı; tür manuel masraf türüdür (oda ücreti olamaz).</summary>
public sealed record PackageComponent(FolioEntryKind Kind, string Description, decimal AmountPerNight, decimal TaxRatePercent);

/// <summary>
/// Paket fiyat (Spec 073): oda ücreti + yemek/hizmet bileşenleri tek gecelik fiyatta. Oda ücreti oda tipinin vergisiyle RoomCharge,
/// bileşenler kendi türü ve vergisiyle ayrı folio kalemi olur (gelir dağılımı korunur). Tanım değişmez; yalnız pasife alınır.
/// </summary>
public sealed class StayPackage
{
    public const int MaxComponents = 8;

    private readonly List<HotelChange> _pending = [];
    private readonly List<PackageComponent> _components;

    private StayPackage(Guid id, TenantId tenantId, string code, string name, Guid roomTypeId, string currency, decimal roomAmount, bool active, IEnumerable<PackageComponent> components)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        RoomTypeId = roomTypeId;
        Currency = currency;
        RoomAmountPerNight = roomAmount;
        Active = active;
        _components = [.. components];
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public Guid RoomTypeId { get; }

    public string Currency { get; }

    /// <summary>Paketin oda ücreti kısmı (brüt, gecelik).</summary>
    public decimal RoomAmountPerNight { get; }

    public bool Active { get; private set; }

    public IReadOnlyList<PackageComponent> Components => _components;

    public decimal TotalPerNight => RoomAmountPerNight + _components.Sum(c => c.AmountPerNight);

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<StayPackage> Define(
        Guid id, TenantId tenantId, string code, string name, RoomType type, decimal roomAmount, IEnumerable<PackageComponent> components, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(components);
        ArgumentNullException.ThrowIfNull(audit);
        var codeResult = HotelRules.Code(code, 20);
        var nameResult = HotelRules.Name(name);
        var list = components.Select(c => c with { Description = (c.Description ?? string.Empty).Trim() }).ToList();
        if (codeResult.IsFailure || nameResult.IsFailure || !HotelRules.IsAmount(roomAmount) || list.Count > MaxComponents
            || list.Any(c => !Enum.IsDefined(c.Kind) || !FolioKinds.IsManualCharge(c.Kind) || c.Description.Length is 0 or > 100 || !HotelRules.IsAmount(c.AmountPerNight) || !HotelRules.IsTaxRate(c.TaxRatePercent)))
        {
            return HotelErrors.PackageInvalid;
        }

        var package = new StayPackage(id, tenantId, codeResult.Value, nameResult.Value, type.Id, type.NightlyRate.Currency, roomAmount, true, list);
        package._pending.Add(HotelChange.Of("PackageDefined", $"{codeResult.Value} {package.TotalPerNight} {package.Currency}/gece", audit, at));
        return package;
    }

    public static StayPackage Restore(
        Guid id, TenantId tenantId, string code, string name, Guid roomTypeId, string currency, decimal roomAmount, bool active, IEnumerable<PackageComponent> components) =>
        new(id, tenantId, code, name, roomTypeId, currency, roomAmount, active, components);

    public bool Matches(string code, Guid roomTypeId, decimal roomAmount, IReadOnlyCollection<PackageComponent> components) =>
        Code == code.Trim() && RoomTypeId == roomTypeId && RoomAmountPerNight == roomAmount && components.Count == _components.Count
        && components.Zip(_components).All(p => p.First == p.Second);

    public void Deactivate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Active)
        {
            Active = false;
            _pending.Add(HotelChange.Of("PackageDeactivated", Code, audit, at));
        }
    }

    /// <summary>Gece gece teklif: her gece oda kısmı (rezervasyon oda ücreti).</summary>
    public StayQuote RoomQuote(DateOnly arrival, DateOnly departure) =>
        new(null, Currency, Enumerable.Range(0, departure.DayNumber - arrival.DayNumber).Select(i => new NightRate(arrival.AddDays(i), RoomAmountPerNight)).ToList());

    public void ClearPendingChanges() => _pending.Clear();
}
