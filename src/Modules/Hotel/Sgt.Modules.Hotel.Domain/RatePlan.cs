using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>
/// Sezon/tarih aralığı fiyatı ve kısıtları (Spec 059). Aralık [From, To): son gün hariç. Rate KDV dahil (brüt) gecelik tutardır.
/// MinNights giriş gününü kapsayan sezonun asgari gece sayısıdır; ClosedToArrival o sezonda giriş, ClosedToDeparture çıkış günü kapalıdır (CTA/CTD).
/// </summary>
public sealed record RateSeason(Guid Id, DateOnly From, DateOnly To, decimal Rate, int MinNights, bool ClosedToArrival, bool ClosedToDeparture);

/// <summary>Bir gecenin fiyatı (rezervasyonda anlık görüntü olarak saklanır).</summary>
public sealed record NightRate(DateOnly Night, decimal Amount);

/// <summary>Konaklama fiyat teklifi: gece gece tutarlar; toplam brüttür.</summary>
public sealed record StayQuote(Guid? RatePlanId, string Currency, IReadOnlyList<NightRate> Nights)
{
    public decimal Total => Nights.Sum(n => n.Amount);

    /// <summary>İlk gecenin fiyatı (rezervasyondaki gecelik fiyat alanı).</summary>
    public decimal FirstNight => Nights[0].Amount;
}

/// <summary>
/// Fiyat planı (Spec 059): oda tipine bağlı taban fiyat + sezon/tarih fiyatları + kısıtlar. Plan para birimi oda tipininkidir.
/// Sezonlar çakışmaz. Fiyat hesabı <see cref="Quote"/> ile yapılır; rezervasyon sonucu anlık görüntü olarak saklar.
/// </summary>
public sealed class RatePlan
{
    public const int MaxSeasons = 200;

    private readonly List<RateSeason> _seasons = [];
    private readonly List<HotelChange> _pending = [];

    private RatePlan(Guid id, TenantId tenantId, Guid roomTypeId, string code, string name, Money baseRate, int minNights, bool active)
    {
        Id = id;
        TenantId = tenantId;
        RoomTypeId = roomTypeId;
        Code = code;
        Name = name;
        BaseRate = baseRate;
        MinNights = minNights;
        Active = active;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid RoomTypeId { get; }

    public string Code { get; }

    public string Name { get; }

    public Money BaseRate { get; }

    /// <summary>Plan geneli asgari gece (sezon asgarisiyle büyük olanı geçerlidir).</summary>
    public int MinNights { get; }

    public bool Active { get; private set; }

    public string Currency => BaseRate.Currency;

    public IReadOnlyList<RateSeason> Seasons => _seasons;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    /// <summary>Yeni sezon eklendi mi (UnitOfWork yalnız yeni satırları yazar).</summary>
    public IReadOnlyList<RateSeason> NewSeasons => _newSeasons;

    private readonly List<RateSeason> _newSeasons = [];

    public static Result<RatePlan> Define(
        Guid id, TenantId tenantId, RoomType roomType, string code, string name, decimal baseRate, int minNights, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(roomType);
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

        if (!HotelRules.IsAmount(baseRate))
        {
            return HotelErrors.InvalidAmount;
        }

        if (minNights is < 1 or > Reservation.MaxNights)
        {
            return HotelErrors.InvalidMinNights;
        }

        var plan = new RatePlan(id, tenantId, roomType.Id, cleanCode.Value, cleanName.Value, Money.Of(baseRate, roomType.NightlyRate.Currency), minNights, true);
        plan._pending.Add(HotelChange.Of("RatePlanDefined", $"{plan.Code} {roomType.Code} {baseRate} {plan.Currency} en az {minNights} gece", audit, at));
        return plan;
    }

    public static RatePlan Restore(
        Guid id, TenantId tenantId, Guid roomTypeId, string code, string name, Money baseRate, int minNights, bool active, IEnumerable<RateSeason> seasons)
    {
        var plan = new RatePlan(id, tenantId, roomTypeId, code, name, baseRate, minNights, active);
        plan._seasons.AddRange(seasons);
        return plan;
    }

    public bool Matches(Guid roomTypeId, string code, string name, decimal baseRate, int minNights) =>
        RoomTypeId == roomTypeId && string.Equals(Code, (code ?? string.Empty).Trim(), StringComparison.Ordinal) && Name == (name ?? string.Empty).Trim()
        && BaseRate.Amount == baseRate && MinNights == minNights;

    /// <summary>Sezon ekler (SeasonId istemci anahtarı). Aralık [from, to) mevcut sezonlarla çakışamaz.</summary>
    public Result AddSeason(Guid seasonId, DateOnly from, DateOnly to, decimal rate, int minNights, bool closedToArrival, bool closedToDeparture, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!Active)
        {
            return HotelErrors.RatePlanInactive;
        }

        if (to.DayNumber <= from.DayNumber || to.DayNumber - from.DayNumber > 800)
        {
            return HotelErrors.InvalidRange;
        }

        if (!HotelRules.IsAmount(rate))
        {
            return HotelErrors.InvalidAmount;
        }

        if (minNights is < 1 or > Reservation.MaxNights)
        {
            return HotelErrors.InvalidMinNights;
        }

        if (_seasons.Count >= MaxSeasons)
        {
            return HotelErrors.TooManySeasons;
        }

        if (_seasons.Exists(s => s.From < to && from < s.To))
        {
            return HotelErrors.SeasonOverlap;
        }

        var season = new RateSeason(seasonId, from, to, rate, minNights, closedToArrival, closedToDeparture);
        _seasons.Add(season);
        _newSeasons.Add(season);
        _pending.Add(HotelChange.Of("RateSeasonAdded", $"{Code} {from:yyyy-MM-dd}/{to:yyyy-MM-dd} {rate} {Currency} en az {minNights} gece CTA={closedToArrival} CTD={closedToDeparture}", audit, at));
        return Result.Success();
    }

    public RateSeason? FindSeason(Guid seasonId) => _seasons.Find(s => s.Id == seasonId);

    public void Deactivate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Active)
        {
            Active = false;
            _pending.Add(HotelChange.Of("RatePlanDeactivated", Code, audit, at));
        }
    }

    public void Activate(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!Active)
        {
            Active = true;
            _pending.Add(HotelChange.Of("RatePlanActivated", Code, audit, at));
        }
    }

    /// <summary>
    /// Giriş/çıkış için fiyat teklifi: her gece için o geceyi kapsayan sezon fiyatı, yoksa taban fiyat. Kısıtlar: asgari gece ve CTA giriş gününü,
    /// CTD çıkış gününü kapsayan sezona göre denetlenir.
    /// </summary>
    public Result<StayQuote> Quote(Guid roomTypeId, DateOnly arrival, DateOnly departure)
    {
        if (!Active)
        {
            return HotelErrors.RatePlanInactive;
        }

        if (roomTypeId != RoomTypeId)
        {
            return HotelErrors.RatePlanMismatch;
        }

        var nights = departure.DayNumber - arrival.DayNumber;
        if (nights < 1 || nights > Reservation.MaxNights)
        {
            return HotelErrors.InvalidStay;
        }

        var arrivalSeason = SeasonOn(arrival);
        if (arrivalSeason is { ClosedToArrival: true })
        {
            return HotelErrors.ClosedToArrival;
        }

        if (SeasonOn(departure) is { ClosedToDeparture: true })
        {
            return HotelErrors.ClosedToDeparture;
        }

        if (nights < Math.Max(MinNights, arrivalSeason?.MinNights ?? 1))
        {
            return HotelErrors.MinNightsNotMet;
        }

        var list = new List<NightRate>(nights);
        for (var day = arrival.DayNumber; day < departure.DayNumber; day++)
        {
            var night = DateOnly.FromDayNumber(day);
            list.Add(new NightRate(night, SeasonOn(night)?.Rate ?? BaseRate.Amount));
        }

        return new StayQuote(Id, Currency, list);
    }

    private RateSeason? SeasonOn(DateOnly day) => _seasons.Find(s => s.From <= day && day < s.To);

    public void ClearPendingChanges()
    {
        _pending.Clear();
        _newSeasons.Clear();
    }
}
