using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum GroupBlockStatus
{
    Active,
    Cancelled,
}

/// <summary>Bloktaki bir oda tipi satırı: ayrılan oda sayısı ve brüt gecelik grup fiyatı (oda tipinin para biriminde).</summary>
public sealed record BlockLine(Guid RoomTypeId, int Rooms, decimal NightlyRate);

/// <summary>
/// Grup bloğu / allotment (Spec 072). Kesinti tarihine (dahil) kadar blokta alınmamış odalar diğer satışlara kapalıdır; sonra serbest kalır.
/// Ana (master) folio kimliği blok kimliğidir. Tanım değişmez; yalnız iptal edilebilir.
/// </summary>
public sealed class GroupBlock
{
    public const int MaxLines = 10;

    public const int MaxRoomsPerLine = 500;

    private readonly List<HotelChange> _pending = [];
    private readonly List<BlockLine> _lines;

    private GroupBlock(Guid id, TenantId tenantId, string code, string name, DateOnly arrival, DateOnly departure, DateOnly cutOff, string currency, GroupBlockStatus status, IEnumerable<BlockLine> lines)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        Arrival = arrival;
        Departure = departure;
        CutOffDate = cutOff;
        Currency = currency;
        Status = status;
        _lines = [.. lines];
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    public string Name { get; }

    public DateOnly Arrival { get; }

    public DateOnly Departure { get; }

    public DateOnly CutOffDate { get; }

    public string Currency { get; }

    public GroupBlockStatus Status { get; private set; }

    public IReadOnlyList<BlockLine> Lines => _lines;

    public int Nights => Departure.DayNumber - Arrival.DayNumber;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<GroupBlock> Create(
        Guid id, TenantId tenantId, string code, string name, DateOnly arrival, DateOnly departure, DateOnly cutOff, string currency, IEnumerable<BlockLine> lines,
        IReadOnlyDictionary<Guid, string> roomTypeCurrencies, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(roomTypeCurrencies);
        ArgumentNullException.ThrowIfNull(audit);
        var codeResult = HotelRules.Code(code, 20);
        var nameResult = HotelRules.Name(name);
        var list = lines.ToList();
        var nights = departure.DayNumber - arrival.DayNumber;
        if (codeResult.IsFailure || nameResult.IsFailure || nights < 1 || nights > Reservation.MaxNights || arrival < today || cutOff > arrival || cutOff < today
            || !SupportedCurrencies.IsSupported(currency) || list.Count is 0 or > MaxLines || list.Select(l => l.RoomTypeId).Distinct().Count() != list.Count
            || list.Any(l => l.Rooms is < 1 or > MaxRoomsPerLine || !HotelRules.IsAmount(l.NightlyRate) || roomTypeCurrencies.GetValueOrDefault(l.RoomTypeId) != currency))
        {
            return HotelErrors.BlockInvalid;
        }

        var block = new GroupBlock(id, tenantId, codeResult.Value, nameResult.Value, arrival, departure, cutOff, currency, GroupBlockStatus.Active, list);
        block._pending.Add(HotelChange.Of("BlockCreated", $"{codeResult.Value} {arrival:yyyy-MM-dd}/{departure:yyyy-MM-dd} {list.Sum(l => l.Rooms)} oda", audit, at));
        return block;
    }

    public static GroupBlock Restore(
        Guid id, TenantId tenantId, string code, string name, DateOnly arrival, DateOnly departure, DateOnly cutOff, string currency, GroupBlockStatus status, IEnumerable<BlockLine> lines) =>
        new(id, tenantId, code, name, arrival, departure, cutOff, currency, status, lines);

    public BlockLine? LineFor(Guid roomTypeId) => _lines.Find(l => l.RoomTypeId == roomTypeId);

    /// <summary>Aynı içerikli istek mi (idempotent tekrar).</summary>
    public bool Matches(string code, DateOnly arrival, DateOnly departure, DateOnly cutOff, string currency, IReadOnlyCollection<BlockLine> lines) =>
        Code == code.Trim() && Arrival == arrival && Departure == departure && CutOffDate == cutOff && Currency == currency
        && lines.Count == _lines.Count && lines.All(l => _lines.Contains(l));

    /// <summary>Blok verilen gün serbest bırakma kuralına göre odaları tutuyor mu (etkin ve kesinti tarihi geçmemiş).</summary>
    public bool HoldsRooms(DateOnly today) => Status == GroupBlockStatus.Active && today <= CutOffDate;

    /// <summary>Blok fiyatından gece gece teklif (rezervasyon anlık görüntüsü).</summary>
    public Result<StayQuote> QuoteFor(Guid roomTypeId)
    {
        var line = LineFor(roomTypeId);
        if (line is null)
        {
            return HotelErrors.BlockLineFull;
        }

        var nights = Enumerable.Range(0, Nights).Select(i => new NightRate(Arrival.AddDays(i), line.NightlyRate)).ToList();
        return new StayQuote(null, Currency, nights);
    }

    public Result Cancel(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == GroupBlockStatus.Cancelled)
        {
            return Result.Success();
        }

        Status = GroupBlockStatus.Cancelled;
        _pending.Add(HotelChange.Of("BlockCancelled", Code, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
