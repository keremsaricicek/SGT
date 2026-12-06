using System.Globalization;
using System.Text;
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
/// aynı dosya iki kez yüklenirse ikinci yükleme yeni okuma üretmez. Her satır ayrı değerlendirilir. Alanlar tırnak içinde olabilir
/// (RFC 4180: virgül, çift tırnak için "", satır sonu). En çok <see cref="MaxBytes"/> bayt ve <see cref="MaxRows"/> satır; metin satır satır işlenir.
/// </summary>
public sealed class ImportReadingsHandler(MeterRecorder recorder, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ImportReadingsCommand, ImportReport>
{
    public const int MaxRows = 5000;

    /// <summary>CSV metninin UTF-8 bayt sınırı (satır başına en çok ~800 bayt × 5000 satır).</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    private static readonly string[] Required = ["asset_number", "read_at", "coin_in", "coin_out", "jackpot", "games_played"];

    public async Task<Result<ImportReport>> Handle(ImportReadingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var csv = command.Csv ?? string.Empty;
        if (csv.Length > MaxBytes || Encoding.UTF8.GetByteCount(csv) > MaxBytes)
        {
            return SlotErrors.CsvTooLarge;
        }

        // Başlık + MaxRows satır + sondaki satır sonu; ayrıştırmadan önce ucuz bir üst sınır.
        if (csv.AsSpan().Count('\n') > MaxRows + 1)
        {
            return SlotErrors.InvalidCsv;
        }

        var records = CsvRecords.Read(csv).GetEnumerator();
        if (!records.MoveNext() || records.Current.Cells is not { } rawHeader)
        {
            return SlotErrors.InvalidCsv;
        }

        var header = rawHeader.Select(h => h.TrimStart('\uFEFF').ToLowerInvariant()).ToList();
        if (Required.Any(r => !header.Contains(r)))
        {
            return SlotErrors.InvalidCsv;
        }

        // Satırlar ayrı kaydedildiği için işlem yarıda kalabilir; denetim kaydı başta açılır ve ilk başarılı kayıtla birlikte yazılır.
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ReadingsImportStarted", "içe aktarma başladı", clock.UtcNow));
        var imported = 0;
        var errors = new List<ImportLineError>();
        while (records.MoveNext())
        {
            var record = records.Current;
            var input = record.Cells is null ? null : Parse(header, record.Cells);
            var result = input is null
                ? SlotErrors.InvalidCsvRow
                : await recorder.Record(command.TenantId, input, command.Audit, new RecordOptions(WriteAudit: false, command.PublishToCasino), ct);
            if (result.IsSuccess)
            {
                imported++;
            }
            else
            {
                errors.Add(new ImportLineError(record.Line, result.Error.Code, result.Error.Message));
            }
        }

        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ReadingsImported", $"{imported} okuma, {errors.Count} hata", clock.UtcNow));
        await unitOfWork.Commit(ct);
        return new ImportReport(imported, errors);
    }

    private static MeterReadingInput? Parse(List<string> header, IReadOnlyList<string> cells)
    {
        if (cells.Count != header.Count)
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

internal readonly record struct CsvRecord(int Line, IReadOnlyList<string>? Cells);

/// <summary>Bellekte ikinci bir kopya/liste üretmeden, tırnaklı alanları destekleyen satır satır CSV okuyucu. Bozuk satırda Cells null döner.</summary>
internal static class CsvRecords
{
    /// <summary>Tek hücre üst sınırı (not 500 + pay); aşan satır hatalı sayılır, bellek/süre sınırlı kalır.</summary>
    public const int MaxCellLength = 1000;

    private static void Append(StringBuilder sb, char c, ref bool valid)
    {
        if (sb.Length < MaxCellLength)
        {
            sb.Append(c);
        }
        else
        {
            valid = false;
        }
    }

    public static IEnumerable<CsvRecord> Read(string text)
    {
        var i = 0;
        var line = 1;
        while (i < text.Length)
        {
            var startLine = line;
            var cells = new List<string>();
            var valid = true;
            var sb = new StringBuilder();
            var quoted = false;
            var cellHasContent = false;
            var recordDone = false;
            while (!recordDone)
            {
                var c = i < text.Length ? text[i] : '\n';
                if (quoted)
                {
                    if (i >= text.Length)
                    {
                        valid = false;
                        recordDone = true;
                        cells.Add(sb.ToString());
                        break;
                    }

                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                    {
                        sb.Append('"');
                        i += 2;
                        continue;
                    }

                    if (c == '"')
                    {
                        quoted = false;
                        i++;
                        // kapanıştan sonra yalnız ayraç, satır sonu veya boşluk gelebilir
                        while (i < text.Length && text[i] is ' ' or '\t' or '\r')
                        {
                            i++;
                        }

                        if (i < text.Length && text[i] is not (',' or '\n'))
                        {
                            valid = false;
                        }

                        continue;
                    }

                    if (c == '\n')
                    {
                        line++;
                    }

                    Append(sb, c, ref valid);
                    i++;
                    continue;
                }

                if (c == '"' && !cellHasContent)
                {
                    sb.Clear();
                    quoted = true;
                    i++;
                    continue;
                }

                if (c is ',' or '\n')
                {
                    cells.Add(sb.ToString().Trim());
                    sb.Clear();
                    cellHasContent = false;
                    i++;
                    if (c == '\n')
                    {
                        line++;
                        recordDone = true;
                    }
                    else if (i >= text.Length)
                    {
                        cells.Add(string.Empty);
                        recordDone = true;
                    }

                    continue;
                }

                cellHasContent |= !char.IsWhiteSpace(c);
                Append(sb, c, ref valid);
                i++;
            }

            if (cells.Count == 1 && cells[0].Length == 0)
            {
                continue; // boş satır
            }

            yield return new CsvRecord(startLine, valid ? cells : null);
        }
    }
}
