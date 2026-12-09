using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Domain;
using Sgt.Modules.GamingFloor.Domain.Slots;

namespace Sgt.Modules.GamingFloor.Application.Ports;

public interface ITableRepository
{
    Task<GamingTable?> Get(TenantId tenantId, Guid tableId, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    Task<IReadOnlyList<GamingTable>> List(TenantId tenantId, CancellationToken ct);

    void Add(GamingTable table);

    /// <summary>[from, to) aralığında kapanmış masa oturumları (kapanış zamanı artan); filtre SQL'de, <paramref name="take"/> kadar.</summary>
    Task<IReadOnlyList<ClosedTableSession>> ClosedSessions(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken ct);
}

public sealed record ClosedTableSession(string TableCode, string Currency, TableSession Session);

public interface IRatingRepository
{
    Task<Rating?> Get(TenantId tenantId, Guid ratingId, CancellationToken ct);

    Task<Rating?> RunningForPlayer(TenantId tenantId, Guid playerId, CancellationToken ct);

    Task<int> RunningAtTable(TenantId tenantId, Guid tableId, CancellationToken ct);

    Task<IReadOnlyList<Rating>> Running(TenantId tenantId, Guid? tableId, CancellationToken ct);

    /// <summary>İstemci RequestId'siyle kayıtlı chip girişi (idempotency); yoksa null.</summary>
    Task<ChipEntry?> FindEntry(TenantId tenantId, Guid requestId, CancellationToken ct);

    Task<bool> SeatTaken(TenantId tenantId, Guid tableId, int seat, CancellationToken ct);

    /// <summary>Masada <paramref name="since"/>'den beri başlayan rating'lerin el değişimleri toplamı (oyuncu açısından).</summary>
    Task<decimal> HandResultSince(TenantId tenantId, Guid tableId, DateTimeOffset since, CancellationToken ct);

    void Add(Rating rating);
}

public interface ITerminalRepository
{
    Task<CasinoTerminal?> Get(TenantId tenantId, Guid terminalId, CancellationToken ct);

    Task<CasinoTerminal?> GetByCode(TenantId tenantId, string normalizedCode, CancellationToken ct);

    /// <summary>Kayıtlı ve iptal edilmemiş cihaz (kod normalleştirilmiş aranır); yoksa null.</summary>
    Task<CasinoTerminal?> FindActive(TenantId tenantId, string terminal, CancellationToken ct);

    Task<IReadOnlyList<CasinoTerminal>> List(TenantId tenantId, CancellationToken ct);

    void Add(CasinoTerminal terminal);
}

public interface ISlotMachineRepository
{
    Task<SlotMachine?> Get(TenantId tenantId, Guid machineId, CancellationToken ct);

    Task<SlotMachine?> GetByAsset(TenantId tenantId, string assetNumber, CancellationToken ct);

    Task<bool> AssetExists(TenantId tenantId, string assetNumber, CancellationToken ct);

    Task<bool> ReadingExists(TenantId tenantId, ReadingSource source, string reference, CancellationToken ct);

    Task<IReadOnlyList<SlotMachine>> List(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<RecordedReading>> ReadingsBetween(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    Task<IReadOnlyList<RecordedReading>> LatestReadings(TenantId tenantId, Guid machineId, int take, CancellationToken ct);

    void Add(SlotMachine machine);

    void AddReading(RecordedReading reading);
}

/// <summary>Bir aggregate'e bağlı olmayan denetim olayları (ör. içe aktarma özeti); commit ile yazılır.</summary>
public interface IFloorEvents
{
    void Publish(TenantId tenantId, FloorChange change);
}

public interface IFloorInbox : IInbox
{
}

public interface IFloorUnitOfWork : IUnitOfWork
{
}
