using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Application.Ratings;
using Sgt.Modules.GamingFloor.Application.Terminals;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Rfid;

public sealed record SeatPlayerByCardCommand(TenantId TenantId, Guid TableId, int? Seat, decimal OpeningChips, AuditContext Audit);

/// <summary>Oyuncu kartını okutarak masaya oturtur: kayıtlı cihaz → kart oku → oyuncu bul → rating başlat (Spec 029 KK3–KK5).</summary>
public sealed class SeatPlayerByCardHandler(
    ITerminalRepository terminals, IRfidReader reader, IPlayerCardResolver cards, ICommandHandler<StartRatingCommand, Guid> start)
    : ICommandHandler<SeatPlayerByCardCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SeatPlayerByCardCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var device = await DeviceRule.Ensure(terminals, command.TenantId, command.Audit, ct);
        if (device.IsFailure)
        {
            return device.Error;
        }

        var reading = await reader.Read(command.Audit.Terminal, ct);
        if (reading.IsFailure)
        {
            return reading.Error;
        }

        var playerId = await cards.FindPlayerByCard(command.TenantId, reading.Value.CardUid, ct);
        if (playerId is null)
        {
            return FloorErrors.CardNotRecognized;
        }

        return await start.Handle(new StartRatingCommand(command.TenantId, command.TableId, playerId.Value, command.Audit, command.Seat, command.OpeningChips), ct);
    }
}
