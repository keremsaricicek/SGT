using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Application.Search;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Tests;

internal sealed class FakePlayers : IPlayerRepository
{
    private readonly List<Player> _items = [];

    public IReadOnlyList<Player> Items => _items;

    public Task<Player?> Get(TenantId tenantId, PlayerId playerId, CancellationToken ct) =>
        Task.FromResult(_items.SingleOrDefault(p => p.TenantId == tenantId && p.Id == playerId));

    public Task<long> NextSequence(TenantId tenantId, CancellationToken ct) =>
        Task.FromResult(_items.Count(p => p.TenantId == tenantId) + 1L);

    public Task<bool> DocumentInUse(TenantId tenantId, DocumentType type, string number, PlayerId? except, CancellationToken ct) =>
        Task.FromResult(_items.Any(p => p.TenantId == tenantId && p.Id != except && p.Details.DocumentType == type && p.Details.DocumentNumber == number));

    public Task<bool> CardInUse(TenantId tenantId, CardNumber number, CancellationToken ct) =>
        Task.FromResult(_items.Any(p => p.TenantId == tenantId && p.Cards.Any(c => c.Number == number)));

    public Task<IReadOnlyList<PlayerSummary>> Search(TenantId tenantId, string term, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PlayerSummary>>([]);

    public Task<IReadOnlyList<HostPlayerView>> ListByHost(TenantId tenantId, UserId hostId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<HostPlayerView>>(_items
            .Where(p => p.TenantId == tenantId && p.HostId == hostId)
            .Select(p => new HostPlayerView(p.Id.Value, p.Number.Value, p.Details.FirstName, p.Details.LastName))
            .Take(take).ToList());

    public void Add(Player player) => _items.Add(player);
}

internal sealed class FakeUnitOfWork : IPlayerUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = PlayerTests.Now;
}
