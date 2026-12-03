using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Ports;

/// <summary>Oyuncu geçmişi okuması (yalnızca ekle-oku; Spec 020 KK1).</summary>
public interface IPlayerHistoryReader
{
    /// <summary>[from, to) aralığındaki kayıtlar, en yeni önce.</summary>
    Task<IReadOnlyList<PlayerHistoryEntry>> Between(
        TenantId tenantId, PlayerId playerId, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken ct);
}
