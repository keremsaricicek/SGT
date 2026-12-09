using System.Collections.Concurrent;
using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;

namespace Sgt.Modules.Assistant.Application;

/// <summary>Kayan pencere hız sınırı: kullanıcı başına dakikada en çok <see cref="Limit"/> mesaj. Bellekte tutulur (tek sunucu).</summary>
public sealed class SlidingWindowRateLimiter(IClock clock) : IRateLimiter
{
    public const int Limit = 20;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<(TenantId, UserId), Queue<DateTimeOffset>> _hits = new();

    public bool TryAcquire(TenantId tenantId, UserId userId)
    {
        var now = clock.UtcNow;
        var queue = _hits.GetOrAdd((tenantId, userId), _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() >= Window)
            {
                queue.Dequeue();
            }

            if (queue.Count >= Limit)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
