using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Infrastructure.Persistence;

/// <summary>Belge numarası oyuncunun belgesiyle eşleşir mi (Hotel Contracts sorgusu). Numara normalleştirilir (harf/rakam, büyük harf); tür bağımsız kör indeks karşılaştırması.</summary>
internal sealed class PlayerDocumentMatchQuery(PlayerDbContext db, PlayerMapping mapping) : IPlayerDocumentMatchQuery
{
    public async Task<bool> Matches(TenantId tenantId, Guid playerId, string documentNumber, CancellationToken ct)
    {
        var digits = new string((documentNumber ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
        if (digits.Length == 0)
        {
            return false;
        }

        var indexes = Enum.GetValues<DocumentType>().Select(t => mapping.DocumentIndex(t, digits)).ToList();
        return await db.Players.AsNoTracking().AnyAsync(p => p.TenantId == tenantId.Value && p.Id == playerId && indexes.Contains(p.DocumentIndex), ct);
    }
}
