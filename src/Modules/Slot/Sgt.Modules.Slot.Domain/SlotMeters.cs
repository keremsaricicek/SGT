using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>
/// Birikimli makine sayaçları. Tutarlar makinenin para birimindedir (decimal, en çok 2 ondalık).
/// <see cref="Drop"/> kasaya (drop box) giren nakit sayacıdır.
/// </summary>
public sealed record SlotMeters(decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, decimal Drop)
{
    public static readonly SlotMeters Zero = new(0, 0, 0, 0, 0);

    /// <summary>Makine kazancı = giren − çıkan − jackpot.</summary>
    public decimal MachineWin => CoinIn - CoinOut - Jackpot;

    public bool IsValid =>
        CoinIn >= 0 && CoinOut >= 0 && Jackpot >= 0 && GamesPlayed >= 0 && Drop >= 0 && TwoDecimals;

    /// <summary>Düzeltme (adjustment) farkı: eksi olabilir, yalnızca ondalık kuralı aranır.</summary>
    public bool IsValidDelta => TwoDecimals;

    public bool IsZero => CoinIn == 0 && CoinOut == 0 && Jackpot == 0 && GamesPlayed == 0 && Drop == 0;

    public bool AnyBelow(SlotMeters previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        return CoinIn < previous.CoinIn || CoinOut < previous.CoinOut || Jackpot < previous.Jackpot
            || GamesPlayed < previous.GamesPlayed || Drop < previous.Drop;
    }

    public SlotMeters Minus(SlotMeters previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        return new(CoinIn - previous.CoinIn, CoinOut - previous.CoinOut, Jackpot - previous.Jackpot, GamesPlayed - previous.GamesPlayed, Drop - previous.Drop);
    }

    public SlotMeters Plus(SlotMeters other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(CoinIn + other.CoinIn, CoinOut + other.CoinOut, Jackpot + other.Jackpot, GamesPlayed + other.GamesPlayed, Drop + other.Drop);
    }

    private bool TwoDecimals =>
        decimal.Round(CoinIn, 2) == CoinIn && decimal.Round(CoinOut, 2) == CoinOut
        && decimal.Round(Jackpot, 2) == Jackpot && decimal.Round(Drop, 2) == Drop;
}

public enum ReadingMethod
{
    Manual,
    Import,
    Device,
}

/// <summary>Bir sayaç okuması. <see cref="Reference"/> tenant içinde benzersiz idempotency anahtarıdır.</summary>
public sealed record MeterReading(
    Guid Id, DateTimeOffset ReadAt, SlotMeters Meters, ReadingMethod Method, string Reference, bool IsReset, string? Note, AuditContext Audit);

/// <summary>Kaydedilmiş okuma ve önceki okumaya göre faaliyet farkı (sıfırlamadan sonra fark yeni değerin kendisidir).</summary>
public sealed record RecordedReading(Guid MachineId, MeterReading Reading, SlotMeters Delta);
