using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Devices;

/// <summary>
/// Okuyucu markası belli olana kadar kayıtlı varsayılan adaptör (kararlar 9b). Gerçek cihaz adaptörü
/// <see cref="ICardReader"/>'ı uygular ve bunun yerine kaydedilir; vendor protokolü yalnızca orada olur.
/// </summary>
internal sealed class UnconfiguredCardReader : ICardReader
{
    public static readonly Error NotConfigured = new("Entry.ReaderNotConfigured", "Kart okuyucu yapılandırılmadı; kart numarasını elle girin.", ErrorKind.Conflict);

    public Task<Result<CardReading>> Read(string terminal, CancellationToken ct) => Task.FromResult<Result<CardReading>>(NotConfigured);
}
