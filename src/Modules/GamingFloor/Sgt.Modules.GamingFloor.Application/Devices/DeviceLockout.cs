using System.Collections.Concurrent;
using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Application.Devices;

/// <summary>
/// Başarısız cihaz denemesi sınırı (güvenli varsayılan: 5 yanlış denemede 15 dk kilit). Ayardan gelir;
/// geçersiz değerler (≤0) varsayılana döner.
/// </summary>
public sealed record DeviceLockoutOptions
{
    public const int DefaultMaxFailures = 5;

    public static readonly TimeSpan DefaultLockDuration = TimeSpan.FromMinutes(15);

    public DeviceLockoutOptions(int maxFailures = DefaultMaxFailures, TimeSpan? lockDuration = null)
    {
        MaxFailures = maxFailures > 0 ? maxFailures : DefaultMaxFailures;
        LockDuration = lockDuration is { } d && d > TimeSpan.Zero ? d : DefaultLockDuration;
    }

    public int MaxFailures { get; }

    public TimeSpan LockDuration { get; }
}

/// <summary>
/// Sayaç anahtarı: (kiracı, terminal, çağıran kullanıcı). Kullanıcı bileşeni sayesinde bir kullanıcının yanlış denemeleri
/// başka kullanıcının (gerçek cihazın) kilidini tetikleyemez.
/// </summary>
public readonly record struct DeviceFailureKey(TenantId Tenant, string Terminal, UserId Actor);

/// <summary>
/// (Kiracı, terminal, kullanıcı) başına başarısız deneme sayacı ve geçici kilit (süreç içi, tekil). Yalnız kayıtlı terminaller izlenir
/// (kayıtsız ad için brute-force edilecek sır yoktur; sınırsız bellek büyümesi de olmaz). Kilit yalnız YANLIŞ denemeleri geri çevirir;
/// doğru sır her zaman kabul edilir (kilit DoS aracı olamaz). Sayaç, son başarısızlıktan LockDuration sonra sıfırlanır.
/// ÇOK SUNUCULU KURULUMDA bu sayaç ortak depoya (ör. Redis/PostgreSQL) taşınmalıdır; süreç içi sayaç örnek başınadır.
/// </summary>
public sealed class DeviceFailureTracker(DeviceLockoutOptions options)
{
    private readonly ConcurrentDictionary<DeviceFailureKey, State> _states = new();

    public bool IsLocked(DeviceFailureKey key, DateTimeOffset now) =>
        _states.TryGetValue(key, out var s) && s.Snapshot(out _, out var lockedUntil, out _) && lockedUntil > now;

    /// <summary>Başarısızlığı sayar; bu deneme kilidi başlattıysa true.</summary>
    public bool RecordFailure(DeviceFailureKey key, DateTimeOffset now) =>
        _states.GetOrAdd(key, _ => new State()).Fail(now, options);

    public void Reset(DeviceFailureKey key) => _states.TryRemove(key, out _);

    private sealed class State
    {
        private readonly object _gate = new();
        private int _failures;
        private DateTimeOffset _lastFailure;
        private DateTimeOffset _lockedUntil;

        public bool Snapshot(out int failures, out DateTimeOffset lockedUntil, out DateTimeOffset last)
        {
            lock (_gate)
            {
                failures = _failures;
                lockedUntil = _lockedUntil;
                last = _lastFailure;
                return true;
            }
        }

        public bool Fail(DateTimeOffset now, DeviceLockoutOptions o)
        {
            lock (_gate)
            {
                if (_lockedUntil > now)
                {
                    return false;
                }

                if (_failures > 0 && now - _lastFailure >= o.LockDuration)
                {
                    _failures = 0;
                }

                _failures++;
                _lastFailure = now;
                if (_failures < o.MaxFailures)
                {
                    return false;
                }

                _failures = 0;
                _lockedUntil = now + o.LockDuration;
                return true;
            }
        }
    }
}
