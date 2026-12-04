using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;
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

    public Task<Player?> FindByActiveCard(TenantId tenantId, CardNumber number, CancellationToken ct) =>
        Task.FromResult(_items.SingleOrDefault(p => p.TenantId == tenantId && p.ActiveCard?.Number == number));

    public Task<IReadOnlyList<PlayerLight>> GetLight(TenantId tenantId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        GetLightCalls++;
        return Task.FromResult<IReadOnlyList<PlayerLight>>(_items
            .Where(p => p.TenantId == tenantId && playerIds.Contains(p.Id.Value))
            .Select(ToLight).ToList());
    }

    public Task<PlayerLight?> FindLightByActiveCard(TenantId tenantId, CardNumber number, CancellationToken ct) =>
        Task.FromResult(_items.Where(p => p.TenantId == tenantId && p.ActiveCard?.Number == number).Select(ToLight).SingleOrDefault());

    /// <summary>Hafif okuma çağrı sayısı (toplu okumanın tek çağrı olduğunu sınamak için).</summary>
    public int GetLightCalls { get; private set; }

    private static PlayerLight ToLight(Player p) =>
        new(p.Id.Value, p.Number.Value, p.Restrictions.Select(r => new RestrictionLight(r.Type, r.Until, r.RemovedAt)).ToList());

    public Task<bool> CardInUse(TenantId tenantId, CardNumber number, CancellationToken ct) =>
        Task.FromResult(_items.Any(p => p.TenantId == tenantId && p.Cards.Any(c => c.Number == number)));

    public Task<IReadOnlyList<PlayerSummary>> Search(TenantId tenantId, string term, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PlayerSummary>>([]);

    public Task<IReadOnlyList<HostPlayerView>> ListByHost(TenantId tenantId, UserId hostId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<HostPlayerView>>(_items
            .Where(p => p.TenantId == tenantId && p.HostId == hostId)
            .Select(p => new HostPlayerView(p.Id.Value, p.Number.Value, p.Details.FirstName, p.Details.LastName))
            .Take(take).ToList());

    public Task<IReadOnlyList<ActiveRestrictionView>> ListActiveRestrictions(TenantId tenantId, RestrictionType? type, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ActiveRestrictionView>>(_items
            .Where(p => p.TenantId == tenantId)
            .SelectMany(p => p.Restrictions.Where(r => r.IsActiveAt(Clock.UtcNow) && (type is null || r.Type == type)).Select(r =>
                new ActiveRestrictionView(p.Id.Value, p.Number.Value, p.Details.FirstName, p.Details.LastName, r.Id, r.Type.ToString(), r.Note, r.Until, r.AddedAt)))
            .Take(take).ToList());

    public FakeClock Clock { get; } = new();

    /// <summary>DB'de belge satırı kalıcı mı (başarısız commit simülasyonunda false).</summary>
    public bool DocumentRowsPersisted { get; set; } = true;

    public bool DocumentRowLookupFails { get; set; }

    public Task<bool> DocumentRowExists(TenantId tenantId, Guid documentId, CancellationToken ct) =>
        DocumentRowLookupFails ? throw new InvalidOperationException("db down") : Task.FromResult(DocumentRowsPersisted);

    public void Add(Player player) => _items.Add(player);
}

internal sealed class FakeUnitOfWork : IPlayerUnitOfWork
{
    public int Commits { get; private set; }

    /// <summary>true ise Commit hata fırlatır (DB yazımı başarısız simülasyonu).</summary>
    public bool Fail { get; set; }

    public Task Commit(CancellationToken ct)
    {
        if (Fail)
        {
            throw new InvalidOperationException("db down");
        }

        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = PlayerTests.Now;
}

/// <summary>Gerçek AES-GCM yerine tersinir sahte koruma: düz metin depoda görünmez, geri çözülür.</summary>
internal sealed class FakeProtector : IPersonalDataProtector
{
    public string Protect(string plaintext) => "enc:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plaintext));

    public string Unprotect(string ciphertext) => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(ciphertext["enc:".Length..]));

    public string BlindIndex(string value) => "idx:" + value;
}

internal sealed class FakeDocumentStore : IPlayerDocumentStore
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public Task Save(string key, byte[] encryptedContent, CancellationToken ct)
    {
        Files[key] = encryptedContent;
        return Task.CompletedTask;
    }

    public Task<byte[]?> Read(string key, CancellationToken ct) => Task.FromResult(Files.GetValueOrDefault(key));

    public Task Delete(string key, CancellationToken ct)
    {
        Files.Remove(key);
        return Task.CompletedTask;
    }
}

/// <summary>Identity'nin personel adı sorgusunun sahtesi: yalnız eklenen kullanıcılar bilinir.</summary>
internal sealed class FakeUserNames : Sgt.Modules.Identity.Contracts.IUserNameQuery
{
    private readonly Dictionary<Guid, string> _names = [];

    public FakeUserNames Add(UserId user, string name)
    {
        _names[user.Value] = name;
        return this;
    }

    public Task<IReadOnlyDictionary<Guid, string>> DisplayNames(TenantId tenantId, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(userIds.Where(_names.ContainsKey).ToDictionary(id => id, id => _names[id]));
}
