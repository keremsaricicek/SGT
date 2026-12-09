using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Ports;

public interface IRoomTypeRepository
{
    Task<RoomType?> Get(TenantId tenantId, Guid roomTypeId, CancellationToken ct);

    /// <summary>Düzenleme/pasife alma için izlenen kayıt (eşzamanlılık xmin ile; Spec 063).</summary>
    Task<RoomType?> GetForUpdate(TenantId tenantId, Guid roomTypeId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(RoomType roomType);

    Task<IReadOnlyList<RoomType>> List(TenantId tenantId, CancellationToken ct);
}

public interface IRoomRepository
{
    Task<Room?> Get(TenantId tenantId, Guid roomId, CancellationToken ct);

    Task<bool> NumberExists(TenantId tenantId, string number, CancellationToken ct);

    /// <summary>Numara başka bir odada (excludeId hariç) kullanılıyor mu.</summary>
    Task<bool> NumberTaken(TenantId tenantId, string number, Guid excludeId, CancellationToken ct);

    void Add(Room room);

    /// <summary>Numaraya göre sıralı; roomTypeId SQL'de süzülür.</summary>
    Task<IReadOnlyList<Room>> List(TenantId tenantId, Guid? roomTypeId, CancellationToken ct);

    /// <summary>Oda tipinde OutOfOrder olmayan oda sayısı.</summary>
    Task<int> CountSellable(TenantId tenantId, Guid roomTypeId, CancellationToken ct);
}

public interface IGuestRepository
{
    Task<Guest?> Get(TenantId tenantId, Guid guestId, CancellationToken ct);

    /// <summary>Belge türü + numarası kör indeksle aranır (şifre çözülmez).</summary>
    Task<bool> DocumentTaken(TenantId tenantId, GuestDocumentType type, string number, CancellationToken ct);

    void Add(Guest guest);

    /// <summary>Belge numarası (tam eşleşme) veya ad/soyad başlangıcı; (soyad, ad, kimlik) sırasıyla imleçli, SQL'de; en çok <paramref name="take"/> satır döner (çağıran take = limit + 1 verir).</summary>
    Task<IReadOnlyList<Guest>> Search(TenantId tenantId, string term, GuestCursor? after, int take, CancellationToken ct);

    /// <summary>Oyuncuya bağlı misafir (Spec 044); yoksa null.</summary>
    Task<Guest?> FindByPlayer(TenantId tenantId, Guid playerId, CancellationToken ct);
}

public sealed record ReservationPageRequest(ReservationStatus? Status, Guid? RoomTypeId, DateOnly? ArrivalFrom, DateOnly? ArrivalTo, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take, Guid? PlayerId = null);

public interface IReservationRepository
{
    Task<Reservation?> Get(TenantId tenantId, Guid reservationId, CancellationToken ct);

    void Add(Reservation reservation);

    /// <summary>Aralıkla çakışan Onaylı/Giriş yapmış rezervasyonların tarihleri; excludeId sayılmaz.</summary>
    Task<IReadOnlyList<(DateOnly Arrival, DateOnly Departure)>> ActiveStays(TenantId tenantId, Guid roomTypeId, DateOnly from, DateOnly to, Guid? excludeId, CancellationToken ct);

    /// <summary>Odada Giriş yapmış konaklama; yoksa null.</summary>
    Task<Reservation?> OccupantOf(TenantId tenantId, Guid roomId, CancellationToken ct);

    /// <summary>Oda numarasına (büyük/küçük harf duyarsız, kırpılmış) göre Giriş yapmış konaklama; yoksa null.</summary>
    Task<Reservation?> InHouseByRoomNumber(TenantId tenantId, string roomNumber, CancellationToken ct);

    /// <summary>Oda tipinde bugünden sonra biten Bekleyen/Onaylı/Giriş yapmış rezervasyon var mı (pasife almayı engeller).</summary>
    Task<bool> HasOpenStays(TenantId tenantId, Guid roomTypeId, DateOnly today, CancellationToken ct);

    /// <summary>Gece denetimi: Giriş yapmış, giriş günü ≤ iş günü olan konaklamalar; kimliğe göre imleçli (afterId'den büyükler), en çok take.</summary>
    Task<IReadOnlyList<Reservation>> InHouseForAudit(TenantId tenantId, DateOnly businessDate, Guid? afterId, int take, CancellationToken ct);

    /// <summary>Gece denetimi: Onaylı ve giriş günü ≤ iş günü olan (girişi yapılmamış) rezervasyonlar; en çok take.</summary>
    Task<IReadOnlyList<Reservation>> MissedArrivals(TenantId tenantId, DateOnly businessDate, int take, CancellationToken ct);

    /// <summary>Oda tipi başına işlem boyunca süren kilit; müsaitlik okuma ile yazma yarışını serileştirir. Commit ile bırakılır.</summary>
    Task LockRoomType(TenantId tenantId, Guid roomTypeId, CancellationToken ct);

    /// <summary>En yeniden eskiye imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<Reservation>> List(TenantId tenantId, ReservationPageRequest page, CancellationToken ct);
}

public interface IHotelUnitOfWork : IUnitOfWork;

/// <summary>Misafir aramasında sonraki sayfanın başlangıcı: son görülen (soyad, ad, kimlik).</summary>
public sealed record GuestCursor(string LastName, string FirstName, Guid Id);

public interface IGuestAnonymizationRepository
{
    Task<GuestAnonymization?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Misafir için karar bekleyen talep var mı.</summary>
    Task<bool> HasPending(TenantId tenantId, Guid guestId, CancellationToken ct);

    void Add(GuestAnonymization request);

    Task<IReadOnlyList<GuestAnonymization>> ListForGuest(TenantId tenantId, Guid guestId, CancellationToken ct);
}

public interface IRatePlanRepository
{
    Task<RatePlan?> Get(TenantId tenantId, Guid ratePlanId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(RatePlan plan);

    Task<IReadOnlyList<RatePlan>> List(TenantId tenantId, Guid? roomTypeId, CancellationToken ct);
}

public interface INightAuditRepository
{
    Task<NightAuditRun?> Get(TenantId tenantId, DateOnly businessDate, CancellationToken ct);

    /// <summary>Son kapanan iş günü; hiç yoksa null.</summary>
    Task<DateOnly?> LastClosed(TenantId tenantId, CancellationToken ct);

    void Add(NightAuditRun run);

    /// <summary>Tenant başına gece denetimi kilidi (işlem boyunca; commit ile bırakılır). Her parti öncesi yeniden alınır.</summary>
    Task Lock(TenantId tenantId, CancellationToken ct);

    /// <summary>En yeni iş gününden eskiye; before verilirse yalnız ondan eskiler; en çok take satır.</summary>
    Task<IReadOnlyList<NightAuditRun>> List(TenantId tenantId, DateOnly? before, int take, CancellationToken ct);
}

/// <summary>Tenant başına gece denetimi zamanlayıcı ayarı (Spec 084): varsayılan KAPALI, çalışma saati yerel saat (varsayılan 03:00).</summary>
public sealed record NightAuditSchedule(TenantId TenantId, bool Enabled, TimeOnly RunAt)
{
    public static readonly TimeOnly DefaultRunAt = new(3, 0);

    public static NightAuditSchedule Default(TenantId tenantId) => new(tenantId, false, DefaultRunAt);
}

public interface INightAuditScheduleRepository
{
    Task<NightAuditSchedule?> Get(TenantId tenantId, CancellationToken ct);

    /// <summary>Ayarı yazar (yoksa ekler) ve denetim olayını aynı unit of work içinde yayımlar.</summary>
    Task Save(NightAuditSchedule schedule, AuditContext audit, DateTimeOffset at, CancellationToken ct);

    /// <summary>Sistem işi için tüm kiracılarda etkin ayarlar (tek sorgu; kiracı verisi okunmaz).</summary>
    Task<IReadOnlyList<NightAuditSchedule>> Enabled(CancellationToken ct);
}
