using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Cards;

/// <summary>Kart UID'sinden oyuncuyu çözer (Spec 023); hafif okuma, oyuncu aggregate'i yüklenmez. Kart değeri hata/log metnine girmez.</summary>
public sealed class PlayerCardQuery(IPlayerRepository players, IClock clock) : IPlayerCardQuery
{
    public async Task<PlayerCardMatchDto?> FindByCard(TenantId tenantId, string cardUid, CancellationToken ct)
    {
        var number = CardNumber.Parse(cardUid);
        if (number.IsFailure)
        {
            return null;
        }

        var player = await players.FindLightByActiveCard(tenantId, number.Value, ct);
        return player is null
            ? null
            : new PlayerCardMatchDto(player.Id, player.Number, player.IsRestricted(clock.UtcNow));
    }
}
