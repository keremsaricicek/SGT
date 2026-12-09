using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Contracts;

/// <summary>
/// Oyuncunun [from, to) aralığında BİTEN rating'lerinin para birimi bazında toplamı (salt okuma, rapor kaynağı).
/// DaysPlayed: iş günü (Asia/Famagusta) olarak en az bir rating bitirdiği gün sayısı; ADT = TheoreticalWin / DaysPlayed.
/// TotalWager = ortalama bahis × saatlik el × süre (teorik kazancın dayandığı bahis hacmi). PlayerResult: oyuncu açısından (kazanç +).
/// </summary>
public sealed record PlayerPlayTotals(Guid PlayerId, string Currency, int DaysPlayed, decimal TheoreticalWin, decimal TotalWager, decimal PlayerResult);

public interface IPlayerPlayQuery
{
    Task<IReadOnlyList<PlayerPlayTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}

/// <summary>Biten rating'lerin bitiş saatine (iş günü yerel saati) göre masa/para birimi toplamı; CasinoResult = −oyuncu sonucu.</summary>
public sealed record TableHourTotals(DateOnly Day, int Hour, string TableCode, string Currency, int Ratings, decimal TheoreticalWin, decimal CasinoResult);

public interface ITableHourlyQuery
{
    Task<IReadOnlyList<TableHourTotals>> ForRange(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
