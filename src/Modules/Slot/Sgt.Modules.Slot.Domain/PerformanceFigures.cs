namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Bir makinenin bir dönemdeki faaliyeti (okuma farkları + düzeltmeler) ve türetilmiş performansı.
/// Gerçek hold = kazanç / giren; teorik kazanç = giren × teorik hold. Giren sıfırsa hold tanımsızdır (null).
/// </summary>
public sealed record PerformanceFigures(SlotMeters Activity, decimal TheoreticalHoldPercent)
{
    public decimal Win => Activity.MachineWin;

    public decimal? ActualHoldPercent =>
        Activity.CoinIn == 0 ? null : decimal.Round(Win / Activity.CoinIn * 100m, 2, MidpointRounding.AwayFromZero);

    public decimal TheoreticalWin => decimal.Round(Activity.CoinIn * TheoreticalHoldPercent / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>Gerçek kazanç − teorik kazanç; eksi = makine beklenenden az kazandırdı.</summary>
    public decimal Variance => Win - TheoreticalWin;
}
