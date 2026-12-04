using System.Collections.Concurrent;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;

namespace Sgt.Modules.HumanResources.Infrastructure.Devices;

/// <summary>
/// Okuyucu markası belli olana kadar kayıtlı varsayılan adaptör (kararlar 9b). Gerçek cihaz adaptörü <see cref="IStaffCardReader"/>'ı uygular ve
/// bunun yerine kaydedilir; vendor protokolü yalnızca orada olur.
/// </summary>
internal sealed class UnconfiguredStaffCardReader : IStaffCardReader
{
    public static readonly Error NotConfigured = new("Hr.ReaderNotConfigured", "Kart okuyucu yapılandırılmadı; kart numarasını elle girin.", ErrorKind.Conflict);

    public Task<Result<StaffCardReading>> Read(string terminal, CancellationToken ct) => Task.FromResult<Result<StaffCardReading>>(NotConfigured);
}

/// <summary>
/// Sahte (simüle) okuyucu adaptörü: demo ve test içindir. <c>HumanResources:SimulatedCardReader=true</c> ile açılır.
/// <see cref="Present"/> terminale bir kart "okutur"; bir sonraki okuma o kartı döner ve kartı tüketir.
/// </summary>
public sealed class SimulatedStaffCardReader : IStaffCardReader
{
    private readonly ConcurrentDictionary<string, string> _pending = new(StringComparer.Ordinal);

    public void Present(string terminal, string cardNumber) => _pending[terminal] = cardNumber;

    public Task<Result<StaffCardReading>> Read(string terminal, CancellationToken ct) =>
        Task.FromResult<Result<StaffCardReading>>(
            _pending.TryRemove(terminal, out var card) ? new StaffCardReading(card) : UnconfiguredStaffCardReader.NotConfigured);
}
