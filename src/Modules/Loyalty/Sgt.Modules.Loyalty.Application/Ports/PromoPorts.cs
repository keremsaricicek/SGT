using Sgt.BuildingBlocks;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Ports;

/// <summary>Olayı Loyalty outbox'ına ekler; <see cref="ILoyaltyUnitOfWork"/> ile aynı transaction'da yazılır.</summary>
public interface ILoyaltyOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

/// <summary>Tekil kupon kodu üretir (12 karakter, karışmayan alfabe, kriptografik rastgele). Benzersizlik depoda doğrulanır.</summary>
public interface ICouponCodeGenerator
{
    string Next();
}

public interface IPromotionRepository
{
    /// <summary>İzlenen kayıt döner; Update ile değişiklik (IssuedCount, durum) satıra yazılır.</summary>
    Task<Promotion?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    Task<IReadOnlyList<Promotion>> List(TenantId tenantId, int take, CancellationToken ct);

    void Add(Promotion promotion);

    void Update(Promotion promotion);

    Task<Coupon?> GetCoupon(TenantId tenantId, Guid id, CancellationToken ct);

    Task<Coupon?> GetCouponByCode(TenantId tenantId, string normalizedCode, CancellationToken ct);

    Task<bool> CouponCodeExists(TenantId tenantId, string normalizedCode, CancellationToken ct);

    /// <summary>Oyuncunun bu kampanyadaki iptal/red olmayan kupon sayısı (SQL sayımı).</summary>
    Task<int> ActiveCouponCount(TenantId tenantId, Guid promotionId, Guid playerId, CancellationToken ct);

    /// <summary>[from, to) aralığında verilen, iptal/red olmayan kuponların TRY toplamı; oyuncu ve/veya veren filtresi (SQL toplamı).</summary>
    Task<decimal> IssuedTotalTry(TenantId tenantId, Guid? playerId, Guid? issuedBy, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    /// <summary>(tenant, oyuncu, gün) için işlem boyunca süren kilit; oyuncu günlük toplam okuma/yazma yarışını serileştirir. Önce veren kilidi (GiverDayTotals.Lock), sonra bu alınır.</summary>
    Task LockPlayerDay(TenantId tenantId, Guid playerId, BusinessDay day, CancellationToken ct);

    void AddCoupon(Coupon coupon);

    void UpdateCoupon(Coupon coupon);

    /// <summary>Yeniden eskiye imleçli liste; filtre SQL'de, Take kadar (çağıran +1 ister).</summary>
    Task<IReadOnlyList<Coupon>> ListCoupons(TenantId tenantId, Guid? playerId, CouponStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct);
}

public interface ITournamentRepository
{
    Task<Tournament?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<IReadOnlyList<Tournament>> List(TenantId tenantId, TournamentStatus? status, int take, CancellationToken ct);

    void Add(Tournament tournament);

    /// <summary>İzlenen turnuvanın durum, kayıt ve ödül değişikliklerini satırlara yazar.</summary>
    void Update(Tournament tournament);
}
