using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Ports;

/// <summary>Garanti ve rezervasyon bağları (Spec 068, 072, 073). Kayıtlar değişmez; yalnız eklenir.</summary>
public interface IFrontOfficeRepository
{
    Task<ReservationGuarantee?> GetGuarantee(TenantId tenantId, Guid reservationId, CancellationToken ct);

    void AddGuarantee(TenantId tenantId, ReservationGuarantee guarantee);

    Task<IReadOnlyList<ReservationLink>> LinksOf(TenantId tenantId, Guid reservationId, CancellationToken ct);

    void AddLink(TenantId tenantId, ReservationLink link);

    /// <summary>Verilen türde, aynı RelatedId'ye bağlı rezervasyon kimlikleri (örn. çoklu oda grubunun üyeleri).</summary>
    Task<IReadOnlyList<Guid>> MembersOf(TenantId tenantId, LinkKind kind, Guid relatedId, CancellationToken ct);
}

/// <summary>
/// Kapı kilidi adaptörü (Spec 071). Vendor protokolü (kart kodlama, kilit yazılımı) yalnız uygulamasındadır; Hotel çekirdeği yalnız bu arayüzü bilir.
/// Gerçek cihaz bağlanana kadar benzetim adaptörü kullanılır.
/// </summary>
public interface IDoorLockAdapter
{
    /// <summary>Odaya geçerli kart yazar; başarıda cihazın opak referansını döner. Referans kişisel veri içermez.</summary>
    Task<Result<string>> IssueKey(TenantId tenantId, string roomNumber, DateTimeOffset validFrom, DateTimeOffset validTo, CancellationToken ct);

    /// <summary>Kartı geçersiz kılar; cihaz erişilemezse hata döner.</summary>
    Task<Result> CancelKey(TenantId tenantId, string vendorRef, CancellationToken ct);
}

public interface IRoomKeyRepository
{
    Task<RoomKey?> Get(TenantId tenantId, Guid keyId, CancellationToken ct);

    void Add(RoomKey key);

    /// <summary>Konaklamanın tüm kartları (izlenen örnekler).</summary>
    Task<IReadOnlyList<RoomKey>> ListByReservation(TenantId tenantId, Guid reservationId, CancellationToken ct);
}

public interface IGroupBlockRepository
{
    Task<GroupBlock?> Get(TenantId tenantId, Guid blockId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(GroupBlock block);

    Task<IReadOnlyList<GroupBlock>> List(TenantId tenantId, CancellationToken ct);

    /// <summary>Bloğun bu oda tipinde alınmış (Bekleyen/Onaylı/Girişli) oda sayısı.</summary>
    Task<int> PickedUp(TenantId tenantId, Guid blockId, Guid roomTypeId, CancellationToken ct);

    /// <summary>Bloğa bağlı etkin (Bekleyen/Onaylı/Girişli) rezervasyon sayısı.</summary>
    Task<int> ActiveMembers(TenantId tenantId, Guid blockId, CancellationToken ct);

    /// <summary>Aralıkla çakışan, kesinti tarihi geçmemiş etkin blokların henüz alınmamış oda toplamı (oda tipi için); excludeBlockId sayılmaz.</summary>
    Task<int> UnpickedRooms(TenantId tenantId, Guid roomTypeId, DateOnly from, DateOnly to, DateOnly today, Guid? excludeBlockId, CancellationToken ct);
}

public interface IStayPackageRepository
{
    Task<StayPackage?> Get(TenantId tenantId, Guid packageId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    void Add(StayPackage package);

    Task<IReadOnlyList<StayPackage>> List(TenantId tenantId, CancellationToken ct);

    /// <summary>Verilen rezervasyonların paket bileşenleri (paketsiz rezervasyon sözlükte yoktur); tek sorgu.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PackageComponent>>> ComponentsFor(TenantId tenantId, IReadOnlyCollection<Guid> reservationIds, CancellationToken ct);
}

public interface IHousekeepingTaskRepository
{
    Task<HousekeepingTask?> Get(TenantId tenantId, Guid taskId, CancellationToken ct);

    void Add(HousekeepingTask task);

    /// <summary>En yeniden eskiye imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<HousekeepingTask>> List(TenantId tenantId, HousekeepingTaskStatus? status, Guid? assignedTo, Guid? roomId, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct);

    /// <summary>Açık (Atandı/Sürüyor) görev sayısı, oda başına; tek sorgu.</summary>
    Task<IReadOnlyDictionary<Guid, int>> OpenCountsByRoom(TenantId tenantId, CancellationToken ct);
}

public sealed record InHouseRoom(Guid RoomId, Guid ReservationId, DateOnly Arrival, DateOnly Departure);

/// <summary>Oda durum raporu için okuma: odada şu an Giriş yapmış konaklamalar (tek sorgu).</summary>
public interface IStayBoardQuery
{
    Task<IReadOnlyList<InHouseRoom>> InHouse(TenantId tenantId, CancellationToken ct);
}
