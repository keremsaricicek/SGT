namespace Sgt.Api.Tests;

/// <summary>
/// Arka plan işlerini (outbox → denetim, puan tüketicisi) sabit sayıya değil KOŞULA bekler.
/// Koşulun tamamı (beklenen tüm olaylar) sağlanana dek yoklar; süre dolarsa son değeri döner, böylece çağıranın Assert'i neyin eksik olduğunu gösterir.
/// Süre cömert (yük altında çok sayıda host ve 1 sn'lik outbox döngüsü yarışır); koşul sağlanınca hemen döner, normal koşuyu yavaşlatmaz.
/// </summary>
internal static class Eventually
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    public static async Task<T> Until<T>(Func<Task<T>> read, Func<T, bool> condition, TimeSpan? timeout = null, TimeSpan? interval = null)
    {
        var limit = TimeProvider.System.GetTimestamp();
        var budget = timeout ?? DefaultTimeout;
        var value = await read();
        while (!condition(value) && TimeProvider.System.GetElapsedTime(limit) < budget)
        {
            await Task.Delay(interval ?? TimeSpan.FromMilliseconds(200));
            value = await read();
        }

        return value;
    }
}
