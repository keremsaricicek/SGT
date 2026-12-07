using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Application.Integration;

/// <summary>
/// Kaynak sistemin (NEXIO, SMIB toplayıcı...) kanonik okuması: kod eşlemesi adaptörde yapılmıştır (vendor → kanonik).
/// Sayaçlar birikimlidir; tutarlar kaynak makinenin para birimindedir.
/// </summary>
public sealed record SourceReading(
    string VendorMachineId, string Sequence, DateTimeOffset ReadAt, decimal CoinIn, decimal CoinOut, decimal Jackpot, long GamesPlayed, bool IsReset);

public sealed record SourceReadResult(IReadOnlyList<SourceReading> Readings, int InvalidCount);

/// <summary>Slot veri kaynağı sözleşmesi: ekranlar ve S Plus yalnız <c>SlotMetersReportedV1</c> görür; kaynak protokolü adaptörde kalır.</summary>
public interface ISlotDataSource
{
    /// <summary>Olaydaki kaynak adı (GamingFloor ReadingSource ile aynı: "Nexio").</summary>
    string Source { get; }

    Task<Result<SourceReadResult>> Read(CancellationToken ct);
}

/// <summary>İstekle gelen içerikten kaynak üretir (dosya yükleme); bilinmeyen kaynak hata döner.</summary>
public interface ISlotDataSourceFactory
{
    Result<ISlotDataSource> FromContent(string source, string content);
}
