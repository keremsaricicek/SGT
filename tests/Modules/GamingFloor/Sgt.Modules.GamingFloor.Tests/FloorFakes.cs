using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Application.Rfid;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Tests;

internal static class FloorFakes
{
    public sealed class Tables : ITableRepository
    {
        public List<GamingTable> Items { get; } = [];

        public Task<GamingTable?> Get(TenantId tenantId, Guid tableId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(t => t.TenantId == tenantId && t.Id == tableId));

        public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) =>
            Task.FromResult(Items.Any(t => t.TenantId == tenantId && t.Code == code));

        public Task<IReadOnlyList<GamingTable>> List(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GamingTable>>(Items.Where(t => t.TenantId == tenantId).ToList());

        public void Add(GamingTable table) => Items.Add(table);

        public Task<IReadOnlyList<ClosedTableSession>> ClosedSessions(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ClosedTableSession>>(Items.Where(t => t.TenantId == tenantId)
                .SelectMany(t => t.Sessions.Where(s => s.ClosedAt >= from && s.ClosedAt < to).Select(s => new ClosedTableSession(t.Code, t.Currency, s))).Take(take).ToList());
    }

    public sealed class Ratings : IRatingRepository
    {
        public List<Rating> Items { get; } = [];

        public Task<Rating?> Get(TenantId tenantId, Guid ratingId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(r => r.TenantId == tenantId && r.Id == ratingId));

        public Task<Rating?> RunningForPlayer(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(r => r.TenantId == tenantId && r.PlayerId == playerId && r.IsRunning));

        public Task<int> RunningAtTable(TenantId tenantId, Guid tableId, CancellationToken ct) =>
            Task.FromResult(Items.Count(r => r.TenantId == tenantId && r.TableId == tableId && r.IsRunning));

        public Task<IReadOnlyList<Rating>> Running(TenantId tenantId, Guid? tableId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Rating>>(Items.Where(r => r.TenantId == tenantId && r.IsRunning && (tableId == null || r.TableId == tableId)).ToList());

        public Task<ChipEntry?> FindEntry(TenantId tenantId, Guid requestId, CancellationToken ct) =>
            Task.FromResult(Items.Where(r => r.TenantId == tenantId).SelectMany(r => r.PendingEntries).FirstOrDefault(e => e.RequestId == requestId));

        public Task<bool> SeatTaken(TenantId tenantId, Guid tableId, int seat, CancellationToken ct) =>
            Task.FromResult(Items.Any(r => r.TenantId == tenantId && r.TableId == tableId && r.IsRunning && r.Seat == seat));

        public Task<decimal> HandResultSince(TenantId tenantId, Guid tableId, DateTimeOffset since, CancellationToken ct) =>
            Task.FromResult(Items.Where(r => r.TenantId == tenantId && r.TableId == tableId && r.StartedAt >= since).Sum(r => r.HandResult));

        public void Add(Rating rating) => Items.Add(rating);
    }

    public sealed class Terminals : ITerminalRepository
    {
        public List<CasinoTerminal> Items { get; } = [];

        public Task<CasinoTerminal?> Get(TenantId tenantId, Guid terminalId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(t => t.TenantId == tenantId && t.Id == terminalId));

        public Task<CasinoTerminal?> GetByCode(TenantId tenantId, string normalizedCode, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(t => t.TenantId == tenantId && t.Code == normalizedCode));

        public Task<CasinoTerminal?> FindActive(TenantId tenantId, string terminal, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(t => t.TenantId == tenantId && t.Code == CasinoTerminal.Normalize(terminal) && t.IsActive));

        public Task<IReadOnlyList<CasinoTerminal>> List(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CasinoTerminal>>(Items.Where(t => t.TenantId == tenantId).ToList());

        public void Add(CasinoTerminal terminal) => Items.Add(terminal);
    }

    public sealed class Events : IFloorEvents
    {
        public List<FloorChange> Items { get; } = [];

        public void Publish(TenantId tenantId, FloorChange change) => Items.Add(change);
    }

    public sealed class Players : IPlayerStatusQuery, IPlayerCardResolver
    {
        public bool Restricted { get; set; }

        public Dictionary<string, Guid> Cards { get; } = [];

        /// <summary>Tek tek GetStatus çağrıları (N+1'i sınamak için); toplu okuma bunu artırmaz.</summary>
        public int SingleCalls { get; private set; }

        public int BatchCalls { get; private set; }

        public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct)
        {
            SingleCalls++;
            return Task.FromResult<PlayerStatusDto?>(new PlayerStatusDto(playerId, "P000001", Restricted));
        }

        public Task<IReadOnlyDictionary<Guid, PlayerStatusDto>> GetStatuses(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
        {
            BatchCalls++;
            return Task.FromResult<IReadOnlyDictionary<Guid, PlayerStatusDto>>(playerIds.Distinct().ToDictionary(id => id, id => new PlayerStatusDto(id, "P000001", Restricted)));
        }

        public Task<Guid?> FindPlayerByCard(TenantId tenantId, string cardUid, CancellationToken ct) =>
            Task.FromResult<Guid?>(Cards.TryGetValue(cardUid, out var id) ? id : null);
    }

    public sealed class UnitOfWork : IFloorUnitOfWork
    {
        public Task Commit(CancellationToken ct) => Task.CompletedTask;
    }

    public sealed class ManualClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
}

internal sealed class FakeCardQuery : IPlayerCardQuery
{
    private readonly Dictionary<string, PlayerCardMatchDto> _cards = [];

    public void Add(string uid, PlayerCardMatchDto match) => _cards[uid] = match;

    public Task<PlayerCardMatchDto?> FindByCard(TenantId tenantId, string cardUid, CancellationToken ct) =>
        Task.FromResult(_cards.GetValueOrDefault(cardUid));
}
