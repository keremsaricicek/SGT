using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.GamingFloor.Application.Rfid;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Infrastructure.Devices;

/// <summary>
/// Okuyucu/yazıcı markası belli olana kadar kayıtlı varsayılan adaptör (kararlar 9b). Gerçek cihaz adaptörü
/// <see cref="IRfidReader"/> ve <see cref="IRfidWriter"/>'ı uygular ve bunun yerine kaydedilir; vendor protokolü yalnızca orada olur.
/// </summary>
public sealed class UnconfiguredRfidDevice : IRfidReader, IRfidWriter
{
    public Task<Result<RfidReading>> Read(string terminal, CancellationToken ct) => Task.FromResult<Result<RfidReading>>(FloorErrors.RfidNotConfigured);

    public Task<Result> Write(string terminal, RfidCardData data, CancellationToken ct) => Task.FromResult<Result>(FloorErrors.RfidNotConfigured);
}

/// <summary>Sahte adaptör (test ve demo): terminal başına sıraya konan kartları okur, yazılanları saklar. Marka/protokol içermez.</summary>
public sealed class SimulatedRfidDevice : IRfidReader, IRfidWriter
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Queue<string>> _cards = [];
    private readonly List<KeyValuePair<string, RfidCardData>> _written = [];

    public IReadOnlyList<KeyValuePair<string, RfidCardData>> Written
    {
        get
        {
            lock (_gate)
            {
                return _written.ToList();
            }
        }
    }

    /// <summary>Terminalin okuyucusuna bir kart koyar (bir sonraki okumada alınır).</summary>
    public void QueueCard(string terminal, string cardUid)
    {
        lock (_gate)
        {
            var key = CasinoTerminal.Normalize(terminal);
            if (!_cards.TryGetValue(key, out var queue))
            {
                _cards[key] = queue = new Queue<string>();
            }

            queue.Enqueue(cardUid);
        }
    }

    public Task<Result<RfidReading>> Read(string terminal, CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult<Result<RfidReading>>(
                _cards.TryGetValue(CasinoTerminal.Normalize(terminal), out var queue) && queue.TryDequeue(out var uid)
                    ? new RfidReading(uid)
                    : FloorErrors.RfidNoCard);
        }
    }

    public Task<Result> Write(string terminal, RfidCardData data, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(data);
        lock (_gate)
        {
            _written.Add(new KeyValuePair<string, RfidCardData>(CasinoTerminal.Normalize(terminal), data));
        }

        return Task.FromResult(Result.Success());
    }
}

/// <summary>
/// Kart UID'sini CasinoPlayer.Contracts üzerinden oyuncuya çözer (Spec 023/029). Tanınmayan, iptal edilmiş veya
/// kısıtlı (yasak/kendini dışlama) oyuncunun kartı "tanınmadı" döner; kart değeri hiçbir yere yazılmaz.
/// </summary>
public sealed class PlayerCardResolver(IPlayerCardQuery cards) : IPlayerCardResolver
{
    public async Task<Guid?> FindPlayerByCard(TenantId tenantId, string cardUid, CancellationToken ct)
    {
        var match = await cards.FindByCard(tenantId, cardUid, ct);
        return match is { IsRestricted: false } ? match.PlayerId : null;
    }
}
