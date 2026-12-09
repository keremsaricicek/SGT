using System.Globalization;
using System.Text.Json;
using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Integration;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Infrastructure.Integration;

/// <summary>
/// NEXIO adaptörü: yalnızca burada NEXIO'ya özgü biçim ve kod adları bilinir (docs/slot-kaynak-sozlesmesi.md). Dışa aktarma biçimi
/// (sözleşme varsayımı, gerçek NEXIO API'si bağlandığında yalnız bu sınıf değişir):
/// <c>{"readings":[{"machine":"NX-17","seq":"1042","at":"2026-12-06T10:00:00Z","reset":false,"meters":{"TOTAL_IN":1000.5,"TOTAL_OUT":900,"JACKPOT":0,"GAMES":120}}]}</c>.
/// Vendor sayaç kodu → kanonik eşlemesi <see cref="MeterCodes"/> (kod değişmeden değişmez; sürümlü). Eksik/negatif/çok ondalıklı kayıt geçersiz sayılır.
/// </summary>
public static class NexioFeedParser
{
    public const string SourceName = "Nexio";

    public const int MaxBytes = 4 * 1024 * 1024;

    public const int MaxReadings = 5000;

    /// <summary>NEXIO sayaç kodu → kanonik sayaç. Değişiklik kod incelemesinden geçer (denetim izi sürüm geçmişidir).</summary>
    public static readonly IReadOnlyDictionary<string, string> MeterCodes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TOTAL_IN"] = "CoinIn",
        ["TOTAL_OUT"] = "CoinOut",
        ["JACKPOT"] = "Jackpot",
        ["GAMES"] = "GamesPlayed",
    };

    public static Result<SourceReadResult> Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content) || content.Length > MaxBytes)
        {
            return SlotErrors.InvalidFeed;
        }

        try
        {
            using var doc = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("readings", out var list) || list.ValueKind != JsonValueKind.Array
                || list.GetArrayLength() > MaxReadings)
            {
                return SlotErrors.InvalidFeed;
            }

            var readings = new List<SourceReading>();
            var invalid = 0;
            foreach (var item in list.EnumerateArray())
            {
                if (TryRead(item) is { } reading)
                {
                    readings.Add(reading);
                }
                else
                {
                    invalid++;
                }
            }

            return new SourceReadResult(readings, invalid);
        }
        catch (JsonException)
        {
            return SlotErrors.InvalidFeed;
        }
    }

    private static SourceReading? TryRead(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("machine", out var machine) || machine.ValueKind != JsonValueKind.String
            || !item.TryGetProperty("seq", out var seq) || seq.ValueKind != JsonValueKind.String
            || !item.TryGetProperty("at", out var at) || at.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var readAt)
            || !item.TryGetProperty("meters", out var meters) || meters.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var machineId = machine.GetString()!.Trim();
        var sequence = seq.GetString()!.Trim();
        if (machineId.Length is < 1 or > 60 || sequence.Length is < 1 or > 60 || machineId.Contains(':') || sequence.Contains(':'))
        {
            return null;
        }

        var values = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (code, canonical) in MeterCodes)
        {
            if (!meters.TryGetProperty(code, out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetDecimal(out var d) || d < 0)
            {
                return null;
            }

            if (canonical != "GamesPlayed" && decimal.Round(d, 2) != d || canonical == "GamesPlayed" && decimal.Truncate(d) != d)
            {
                return null;
            }

            values[canonical] = d;
        }

        var reset = item.TryGetProperty("reset", out var r) && r.ValueKind == JsonValueKind.True;
        return new SourceReading(machineId, sequence, readAt, values["CoinIn"], values["CoinOut"], values["Jackpot"], (long)values["GamesPlayed"], reset);
    }
}

/// <summary>İçerikten (yüklenen dosya / sahte kaynak) okuyan NEXIO veri kaynağı.</summary>
public sealed class NexioContentDataSource(string content) : ISlotDataSource
{
    public string Source => NexioFeedParser.SourceName;

    public Task<Result<SourceReadResult>> Read(CancellationToken ct) => Task.FromResult(NexioFeedParser.Parse(content));
}

/// <summary>Diskteki NEXIO dışa aktarma dosyasından okuyan kaynak (yol yapılandırmadan gelir; yol kullanıcı girdisi değildir).</summary>
public sealed class NexioFileDataSource(string path) : ISlotDataSource
{
    public string Source => NexioFeedParser.SourceName;

    public async Task<Result<SourceReadResult>> Read(CancellationToken ct)
    {
        var info = new FileInfo(path);
        return !info.Exists || info.Length > NexioFeedParser.MaxBytes
            ? SlotErrors.InvalidFeed
            : NexioFeedParser.Parse(await File.ReadAllTextAsync(path, ct));
    }
}

public sealed class SlotDataSourceFactory : ISlotDataSourceFactory
{
    public Result<ISlotDataSource> FromContent(string source, string content) =>
        string.Equals(source?.Trim(), NexioFeedParser.SourceName, StringComparison.OrdinalIgnoreCase)
            ? new NexioContentDataSource(content)
            : SlotErrors.UnknownSource;
}
