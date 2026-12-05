using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Meters;

public sealed record ImportReadingsCommand(TenantId TenantId, string Csv, AuditContext Audit, bool PublishToCasino = true);

public sealed record ImportLineError(int Line, string Code, string Message);

public sealed record ImportReport(int Imported, IReadOnlyList<ImportLineError> Errors);

/// <summary>
/// Toplu CSV içe aktarma. Başlık satırı zorunludur; sütun adları: asset_number, read_at, coin_in, coin_out, jackpot, games_played
/// (zorunlu) ve drop, reference, reset, note (isteğe bağlı). Sütun sırası serbesttir. Referans yoksa "varlık|zaman" kullanılır;
/// aynı dosya iki kez yüklenirse ikinci yükleme yeni okuma üretmez. Her satır ayrı değerlendirilir.
/// </summary>
public sealed class ImportReadingsHandler(MeterRecorder recorder, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ImportReadingsCommand, ImportReport>
{
    public const int MaxRows = 5000;

    private static readonly string[] Required = ["asset_number", "read_at", "coin_in", "coin_out", "jackpot", "games_played"];

    public async Task<Result<ImportReport>> Handle(ImportReadingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var lines = command.Csv.Split('\n').Select(l => l.Trim()).ToList();
        var header = lines.Count == 0 ? null : lines[0].TrimStart('﻿').Split(',').Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (header is null || Required.Any(r => !header.Contains(r)) || lines.Count - 1 > MaxRows)
        {
            return SlotErrors.InvalidCsv;
        }

        var imported = 0;
        var errors = new List<ImportLineError>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;
            }

            var input = Parse(header, lines[i]);
            var result = input is null
                ? SlotErrors.InvalidCsvRow
                : await recorder.Record(command.TenantId, input, command.Audit, new RecordOptions(WriteAudit: false, command.PublishToCasino), ct);
            if (result.IsSuccess)
            {
                imported++;
            }
            else
            {
                errors.Add(new ImportLineError(i + 1, result.Error.Code, result.Error.Message));
            }
        }

        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ReadingsImported", $"{imported} okuma, {errors.Count} hata", clock.UtcNow));
        await unitOfWork.Commit(ct);
        return new ImportReport(imported, errors);
    }

    private static MeterReadingInput? Parse(List<string> header, string line)
    {
        var cells = line.Split(',').Select(c => c.Trim()).ToArray();
        if (cells.Length != header.Count)
        {
            return null;
        }

        string Cell(string name) => header.IndexOf(name) is var i and >= 0 ? cells[i] : string.Empty;
        var ok = DateTimeOffset.TryParse(Cell("read_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var readAt)
            & decimal.TryParse(Cell("coin_in"), NumberStyles.Number, CultureInfo.InvariantCulture, out var coinIn)
            & decimal.TryParse(Cell("coin_out"), NumberStyles.Number, CultureInfo.InvariantCulture, out var coinOut)
            & decimal.TryParse(Cell("jackpot"), NumberStyles.Number, CultureInfo.InvariantCulture, out var jackpot)
            & long.TryParse(Cell("games_played"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var games);
        var drop = 0m;
        if (Cell("drop").Length > 0 && !decimal.TryParse(Cell("drop"), NumberStyles.Number, CultureInfo.InvariantCulture, out drop))
        {
            ok = false;
        }

        if (!ok)
        {
            return null;
        }

        var asset = Cell("asset_number").ToUpperInvariant();
        var reference = Cell("reference").Length > 0 ? Cell("reference") : $"{asset}|{readAt.UtcDateTime:O}";
        var reset = string.Equals(Cell("reset"), "true", StringComparison.OrdinalIgnoreCase);
        var note = Cell("note").Length > 0 ? Cell("note") : null;
        return new MeterReadingInput(asset, readAt, new SlotMeters(coinIn, coinOut, jackpot, games, drop), ReadingMethod.Import, reference, reset, note);
    }
}
