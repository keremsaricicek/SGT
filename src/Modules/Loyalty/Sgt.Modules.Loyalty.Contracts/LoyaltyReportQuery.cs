using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Contracts;

/// <summary>[from, to) aralığında verilmiş (Granted/Approved) comp tutarı, oyuncu/para birimi bazında.</summary>
public sealed record PlayerCompRangeTotal(Guid PlayerId, string Currency, decimal Amount);

/// <summary>[from, to) aralığında kazanılan puan, oyuncu bazında.</summary>
public sealed record PlayerPointsRangeTotal(Guid PlayerId, long PointsEarned);

/// <summary>Rapor kaynağı: oyuncu başına comp ve puan toplamları (salt okuma, SQL'de toplanır).</summary>
public interface IPlayerLoyaltyReportQuery
{
    Task<IReadOnlyList<PlayerCompRangeTotal>> Comps(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    Task<IReadOnlyList<PlayerPointsRangeTotal>> Points(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
