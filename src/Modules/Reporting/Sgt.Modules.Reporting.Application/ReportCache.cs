using System.Collections.Concurrent;
using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Application;

/// <summary>Önbellekten gelen değer, hesaplandığı an ve kaynak hatası yüzünden eski kalıp kalmadığı.</summary>
public sealed record Cached<T>(T Value, DateTimeOffset UpdatedAt, bool IsFallback);

/// <summary>
/// Kısa TTL'li bellek içi okuma önbelleği (Spec 030 KK5). Anahtar tenant içermelidir. Kaynak hata verirse son iyi değer
/// <see cref="Cached{T}.IsFallback"/> ile döner; hiç değer yoksa hata yükselir. Sunucu yeniden başlayınca boşalır (salt okuma, veri kaybı yok).
/// </summary>
public sealed class ReportCache(IClock clock)
{
    private const int PruneThreshold = 2000;
    private static readonly TimeSpan Retention = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public async Task<Cached<T>> GetOrCompute<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> compute, CancellationToken ct)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(compute);
        var now = clock.UtcNow;
        var known = _entries.TryGetValue(key, out var entry) && entry.Value is T;
        if (known && now - entry!.At < ttl)
        {
            return new Cached<T>((T)entry.Value, entry.At, false);
        }

        try
        {
            var value = await compute(ct);
            var at = clock.UtcNow;
            _entries[key] = new Entry(value, at);
            Prune(at);
            return new Cached<T>(value, at, false);
        }
        catch (Exception e) when (known && e is not OperationCanceledException)
        {
            return new Cached<T>((T)entry!.Value, entry.At, true);
        }
    }

    private void Prune(DateTimeOffset now)
    {
        if (_entries.Count < PruneThreshold)
        {
            return;
        }

        foreach (var pair in _entries.Where(p => now - p.Value.At > Retention))
        {
            _entries.TryRemove(pair.Key, out _);
        }
    }

    private sealed record Entry(object Value, DateTimeOffset At);
}
