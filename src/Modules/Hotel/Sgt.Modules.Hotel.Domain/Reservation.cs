using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum ReservationStatus
{
    Requested,
    Approved,
    Rejected,
    Cancelled,
    NoShow,
    CheckedIn,
    CheckedOut,
}

public enum ReservationSource
{
    FrontDesk,
    CasinoHost,
    Marketing,
}

/// <summary>
/// Rezervasyon ve konaklama (Spec 041, 044). Fiyat/vergi anlık görüntüdür. Resepsiyon kaynaklı Onaylı doğar; casino host/marketing talebi
/// Requested doğar ve talebi açandan farklı bir kullanıcı onaylar (dört göz).
/// </summary>
public sealed class Reservation
{
    public const int MaxNights = 60;

    private readonly List<HotelChange> _pending = [];

    private Reservation(
        Guid id, TenantId tenantId, Guid roomTypeId, DateOnly arrival, DateOnly departure, int adults, Money nightlyRate, decimal taxRatePercent,
        ReservationSource source, ReservationStatus status, UserId requestedBy, DateTimeOffset createdAt, Guid? guestId, Guid? playerId)
    {
        Id = id;
        TenantId = tenantId;
        RoomTypeId = roomTypeId;
        Arrival = arrival;
        Departure = departure;
        Adults = adults;
        NightlyRate = nightlyRate;
        TaxRatePercent = taxRatePercent;
        Source = source;
        Status = status;
        RequestedBy = requestedBy;
        CreatedAt = createdAt;
        GuestId = guestId;
        PlayerId = playerId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid RoomTypeId { get; }

    public DateOnly Arrival { get; }

    public DateOnly Departure { get; }

    public int Adults { get; }

    public Money NightlyRate { get; }

    public decimal TaxRatePercent { get; }

    /// <summary>Fiyatın geldiği fiyat planı (Spec 059); yoksa oda tipi taban fiyatı.</summary>
    public Guid? RatePlanId { get; private set; }

    /// <summary>Konaklamanın brüt toplamı (anlık görüntü; gece fiyatlarının toplamı).</summary>
    public decimal TotalAmount { get; private set; }

    /// <summary>Gece gece fiyat anlık görüntüsü; boşsa her gece <see cref="NightlyRate"/>. Yalnız tek kayıt okumalarında (Get) yüklenir.</summary>
    public IReadOnlyList<NightRate> NightRates => _nightRates;

    private readonly List<NightRate> _nightRates = [];

    public ReservationSource Source { get; }

    public ReservationStatus Status { get; private set; }

    public UserId RequestedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public Guid? GuestId { get; private set; }

    public Guid? PlayerId { get; private set; }

    /// <summary>
    /// Oyuncu bağı casino talebinden mi geldi (Source ≠ FrontDesk; dört gözle onaylanan talep). Misafir kaydından kopyalanan oyuncu (AssignGuest) bunu sağlamaz;
    /// comp ödemesi yalnız bu durumda yapılır.
    /// </summary>
    public bool PlayerFromCasinoRequest => Source != ReservationSource.FrontDesk && PlayerId is not null;

    public Guid? RoomId { get; private set; }

    /// <summary>Onay kararı (yalnız Requested doğan rezervasyonlarda); yoksa null.</summary>
    public FourEyesDecision? Decision { get; private set; }

    public DateTimeOffset? CheckedInAt { get; private set; }

    public DateTimeOffset? CheckedOutAt { get; private set; }

    public int Nights => Departure.DayNumber - Arrival.DayNumber;

    public string Currency => NightlyRate.Currency;

    public bool OccupiesInventory => Status is ReservationStatus.Approved or ReservationStatus.CheckedIn;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    /// <summary>Bir gecenin ücreti: anlık görüntüde varsa o gecenin fiyatı, yoksa gecelik fiyat.</summary>
    public decimal RateForNight(DateOnly night) => _nightRates.Find(n => n.Night == night)?.Amount ?? NightlyRate.Amount;

    public static Result<Reservation> Request(
        Guid id, TenantId tenantId, RoomType roomType, DateOnly arrival, DateOnly departure, int adults, ReservationSource source, Guid? guestId, Guid? playerId,
        DateOnly today, AuditContext audit, DateTimeOffset at, StayQuote? quote = null)
    {
        ArgumentNullException.ThrowIfNull(roomType);
        ArgumentNullException.ThrowIfNull(audit);
        var nights = departure.DayNumber - arrival.DayNumber;
        if (nights < 1 || nights > MaxNights || arrival < today)
        {
            return HotelErrors.InvalidStay;
        }

        if (adults < 1 || adults > roomType.MaxOccupancy)
        {
            return HotelErrors.InvalidOccupancy;
        }

        if (!Enum.IsDefined(source) || (source != ReservationSource.FrontDesk && playerId is null))
        {
            return HotelErrors.SourcePlayerRequired;
        }

        if (quote is not null && (quote.Currency != roomType.NightlyRate.Currency || quote.Nights.Count != nights || quote.Nights[0].Night != arrival))
        {
            return HotelErrors.InvalidStay;
        }

        var status = source == ReservationSource.FrontDesk ? ReservationStatus.Approved : ReservationStatus.Requested;
        var rate = quote is null ? roomType.NightlyRate : Money.Of(quote.FirstNight, quote.Currency);
        var r = new Reservation(id, tenantId, roomType.Id, arrival, departure, adults, rate, roomType.TaxRatePercent, source, status, audit.Actor, at, guestId, playerId)
        {
            RatePlanId = quote?.RatePlanId,
            TotalAmount = quote?.Total ?? decimal.Round(roomType.NightlyRate.Amount * nights, 2),
        };
        if (quote is not null)
        {
            r._nightRates.AddRange(quote.Nights);
        }

        if (status == ReservationStatus.Requested)
        {
            r.Decision = FourEyesDecision.Request(audit.Actor);
        }

        r._pending.Add(HotelChange.Of(status == ReservationStatus.Requested ? "Requested" : "Created", $"{arrival:yyyy-MM-dd}/{departure:yyyy-MM-dd} {roomType.Code} {adults} kişi {source}", audit, at));
        return r;
    }

    public static Reservation Restore(
        Guid id, TenantId tenantId, Guid roomTypeId, DateOnly arrival, DateOnly departure, int adults, Money nightlyRate, decimal taxRatePercent, ReservationSource source,
        ReservationStatus status, UserId requestedBy, DateTimeOffset createdAt, Guid? guestId, Guid? playerId, Guid? roomId, FourEyesDecision? decision,
        DateTimeOffset? checkedInAt, DateTimeOffset? checkedOutAt, Guid? ratePlanId = null, decimal? totalAmount = null, IEnumerable<NightRate>? nightRates = null)
    {
        var r = new Reservation(id, tenantId, roomTypeId, arrival, departure, adults, nightlyRate, taxRatePercent, source, status, requestedBy, createdAt, guestId, playerId)
        {
            RoomId = roomId,
            Decision = decision,
            CheckedInAt = checkedInAt,
            CheckedOutAt = checkedOutAt,
            RatePlanId = ratePlanId,
            TotalAmount = totalAmount ?? decimal.Round(nightlyRate.Amount * (departure.DayNumber - arrival.DayNumber), 2),
        };
        if (nightRates is not null)
        {
            r._nightRates.AddRange(nightRates);
        }

        return r;
    }

    /// <summary>Aynı içerikli istek mi (idempotent tekrar için).</summary>
    public bool Matches(Guid roomTypeId, DateOnly arrival, DateOnly departure, int adults, ReservationSource source, Guid? guestId, Guid? playerId, Guid? ratePlanId = null) =>
        RoomTypeId == roomTypeId && Arrival == arrival && Departure == departure && Adults == adults && Source == source && GuestId == guestId && PlayerId == playerId && RatePlanId == ratePlanId;

    /// <summary>Başka bir kullanıcı karar verir. Onayın müsaitlik yeniden kontrolü handler'dadır.</summary>
    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.Requested || Decision is null)
        {
            return HotelErrors.InvalidStatus;
        }

        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        Status = approve ? ReservationStatus.Approved : ReservationStatus.Rejected;
        _pending.Add(HotelChange.Of(approve ? "Approved" : "Rejected", Id.ToString(), audit, at));
        return Result.Success();
    }

    public Result AssignGuest(Guid guestId, Guid? guestPlayerId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status is not (ReservationStatus.Requested or ReservationStatus.Approved))
        {
            return HotelErrors.InvalidStatus;
        }

        // Casino talebindeki oyuncunun comp hakkı başka misafire akmasın: atanmış misafir yalnız o oyuncuya bağlı kayıtla değişebilir (belge eşleşmesi bağ sırasında yapılmıştır).
        if (PlayerFromCasinoRequest && GuestId is not null && GuestId != guestId && guestPlayerId != PlayerId)
        {
            return HotelErrors.GuestChangeForbidden;
        }

        GuestId = guestId;
        if (PlayerId is null && guestPlayerId is { } player)
        {
            PlayerId = player;
        }

        _pending.Add(HotelChange.Of("GuestAssigned", $"misafir {guestId}", audit, at));
        return Result.Success();
    }

    /// <summary>Casino talebi onaylandığında oyuncunun bağlı misafiri atanır (Spec 044 KK2).</summary>
    public void AttachGuestOnApproval(Guid guestId)
    {
        GuestId ??= guestId;
    }

    public Result Cancel(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status is not (ReservationStatus.Approved or ReservationStatus.Requested))
        {
            return HotelErrors.InvalidStatus;
        }

        Status = ReservationStatus.Cancelled;
        _pending.Add(HotelChange.Of("Cancelled", Id.ToString(), audit, at));
        return Result.Success();
    }

    public Result MarkNoShow(DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.Approved)
        {
            return HotelErrors.InvalidStatus;
        }

        if (today <= Arrival)
        {
            return HotelErrors.NoShowTooEarly;
        }

        Status = ReservationStatus.NoShow;
        _pending.Add(HotelChange.Of("NoShow", Id.ToString(), audit, at));
        return Result.Success();
    }

    /// <summary>Gece denetiminde (Spec 060): iş günü kapanırken girişi yapılmamış, giriş günü ≤ iş günü olan Onaylı rezervasyon No-show olur.</summary>
    public Result MarkNoShowAtAudit(DateOnly businessDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.Approved)
        {
            return HotelErrors.InvalidStatus;
        }

        if (businessDate < Arrival)
        {
            return HotelErrors.NoShowTooEarly;
        }

        Status = ReservationStatus.NoShow;
        _pending.Add(HotelChange.Of("NoShow", $"gece denetimi {businessDate:yyyy-MM-dd}", audit, at));
        return Result.Success();
    }

    /// <summary>Giriş (Spec 041 KK9). Oda uygunluğu (temiz, boş) handler'da okunur; burada durum ve eşleşme kuralları uygulanır.</summary>
    public Result CheckIn(Room room, bool roomOccupied, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.Approved)
        {
            return HotelErrors.InvalidStatus;
        }

        if (today < Arrival)
        {
            return HotelErrors.NotYetArrival;
        }

        if (GuestId is null)
        {
            return HotelErrors.GuestRequired;
        }

        if (room.RoomTypeId != RoomTypeId)
        {
            return HotelErrors.RoomTypeMismatch;
        }

        if (!room.IsSellable)
        {
            return HotelErrors.RoomNotReady;
        }

        if (roomOccupied)
        {
            return HotelErrors.RoomOccupied;
        }

        Status = ReservationStatus.CheckedIn;
        RoomId = room.Id;
        CheckedInAt = at;
        _pending.Add(HotelChange.Of("CheckedIn", $"oda {room.Number}", audit, at));
        return Result.Success();
    }

    /// <summary>Çıkış (Spec 042 KK7). Folio dengesi handler'da doğrulanır.</summary>
    public Result CheckOut(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.CheckedIn)
        {
            return HotelErrors.InvalidStatus;
        }

        Status = ReservationStatus.CheckedOut;
        CheckedOutAt = at;
        _pending.Add(HotelChange.Of("CheckedOut", Id.ToString(), audit, at));
        return Result.Success();
    }

    /// <summary>
    /// Değiştirme (Spec 068): onaylı resepsiyon rezervasyonu iptal edilir, yerine yenisi açılır (fiyat anlık görüntüsü yeniden alınır; değer kayıtları değişmez).
    /// Yeni kimlik değişiklik detayına yazılır.
    /// </summary>
    public Result CancelForModification(Guid newReservationId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.Approved || Source != ReservationSource.FrontDesk)
        {
            return HotelErrors.ReservationNotModifiable;
        }

        Status = ReservationStatus.Cancelled;
        _pending.Add(HotelChange.Of("Modified", $"yeni rezervasyon {newReservationId}", audit, at));
        return Result.Success();
    }

    /// <summary>
    /// Oda değişimi / upgrade (Spec 069). Aynı tipte değişim: <paramref name="upgrade"/> false; farklı tipe geçiş: upgrade true (fatura tipi rezervasyondaki kalır,
    /// ek ücret folioya ayrıca yazılır). Hedef oda satılabilir ve boş olmalı; eski odayı Dirty yapmak handler'ın işidir.
    /// </summary>
    public Result MoveRoom(Room room, string fromNumber, bool roomOccupied, bool upgrade, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != ReservationStatus.CheckedIn || RoomId is null || room.Id == RoomId || !room.IsSellable || roomOccupied)
        {
            return HotelErrors.RoomMoveInvalid;
        }

        if (upgrade && room.RoomTypeId == RoomTypeId)
        {
            return HotelErrors.UpgradeSameType;
        }

        if (!upgrade && room.RoomTypeId != RoomTypeId)
        {
            return HotelErrors.RoomTypeMismatchForMove;
        }

        RoomId = room.Id;
        _pending.Add(HotelChange.Of(upgrade ? "Upgraded" : "RoomMoved", $"oda {fromNumber} → {room.Number}", audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}

/// <summary>Müsaitlik hesabı (Spec 041 KK6): çakışma günü giriş ≤ gün &lt; çıkış. Gün başına döngü yok; konaklama sınırlarında süpürme (O(n log n)).</summary>
public static class Availability
{
    /// <summary>Aralıktaki en az boş oda sayısı (negatifse aşırı satış). from &lt; to olmalıdır.</summary>
    public static int MinFree(int sellableRooms, IEnumerable<(DateOnly Arrival, DateOnly Departure)> stays, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(stays);
        var lo = from.DayNumber;
        var hi = to.DayNumber;
        var points = new List<(int Day, int Delta)>();
        foreach (var (arrival, departure) in stays)
        {
            var start = Math.Max(arrival.DayNumber, lo);
            var end = Math.Min(departure.DayNumber, hi);
            if (start < end)
            {
                points.Add((start, 1));
                points.Add((end, -1));
            }
        }

        // Aynı günde çıkışlar girişlerden önce işlenir (çıkış günü boştur).
        points.Sort((a, b) => a.Day != b.Day ? a.Day.CompareTo(b.Day) : a.Delta.CompareTo(b.Delta));
        int used = 0, peak = 0;
        foreach (var (_, delta) in points)
        {
            used += delta;
            peak = Math.Max(peak, used);
        }

        return sellableRooms - peak;
    }

    /// <summary>from &lt; to ve en çok maxDays gün; DateOnly taşması olmadan DayNumber ile denetlenir.</summary>
    public static bool IsValidRange(DateOnly from, DateOnly to, int maxDays) => to.DayNumber > from.DayNumber && to.DayNumber - from.DayNumber <= maxDays;
}
