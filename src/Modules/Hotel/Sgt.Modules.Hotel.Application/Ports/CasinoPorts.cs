using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Ports;

public interface IHotelInbox : IInbox;

public interface IRoomCompRepository
{
    Task<bool> Exists(TenantId tenantId, Guid compId, CancellationToken ct);

    void Add(RoomCompGrant grant);

    /// <summary>Oyuncu başına işlem boyunca süren kilit; okuma ve yazma serileşir. Commit ile bırakılır.</summary>
    Task LockPlayer(TenantId tenantId, Guid playerId, CancellationToken ct);

    /// <summary>Σ hak − Σ otelin kapattığı comp ödemeleri (ters kayıtlar düşülür), verilen para biriminde.</summary>
    Task<decimal> Remaining(TenantId tenantId, Guid playerId, string currency, CancellationToken ct);
}

public interface IUnmatchedChargeRepository
{
    Task<UnmatchedRoomCharge?> Get(TenantId tenantId, Guid paymentId, CancellationToken ct);

    void Add(UnmatchedRoomCharge charge);

    Task<IReadOnlyList<UnmatchedRoomCharge>> List(TenantId tenantId, UnmatchedStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct);
}
