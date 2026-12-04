using Sgt.BuildingBlocks;

namespace Sgt.Modules.Accounting.Domain;

public enum JournalSource
{
    Manual,
    Auto,
    Reversal,
}

/// <summary>Kullanıcının/eşlemenin istediği satır: işaretli tutar (borç +, alacak −). Kur ve TRY karşılığı yevmiye kurulurken eklenir.</summary>
public sealed record JournalLineDraft(string AccountCode, string Currency, decimal Amount, string? Memo);

/// <summary>Yevmiye satırı (append-only). Amount işaretli; RateTry kayıt anındaki kur, TryAmount yuvarlanmış TRY karşılığı.</summary>
public sealed record JournalLine(string AccountCode, string Currency, decimal Amount, decimal RateTry, decimal TryAmount, string? Memo);

/// <summary>
/// Yevmiye kaydı (Spec 034). Değişmez: yalnız yazılır. Her para biriminde satır toplamı sıfırdır, en az 2 satır vardır.
/// Düzeltme yalnız <see cref="ReverseOf"/> ile üretilen ters kayıtla yapılır.
/// </summary>
public sealed class Journal
{
    public const int MaxDescriptionLength = 500;
    public const int MaxLines = 200;
    public const int MaxMemoLength = 200;

    private Journal(
        Guid id, TenantId tenantId, long number, DateOnly entryDate, string description, JournalSource source, string? sourceKey,
        Guid? sourceEventId, int sourceSeq, Guid? reversesJournalId, IReadOnlyList<JournalLine> lines, AuditContext audit, DateTimeOffset postedAt)
    {
        Id = id;
        TenantId = tenantId;
        Number = number;
        EntryDate = entryDate;
        Description = description;
        Source = source;
        SourceKey = sourceKey;
        SourceEventId = sourceEventId;
        SourceSeq = sourceSeq;
        ReversesJournalId = reversesJournalId;
        Lines = lines;
        Audit = audit;
        PostedAt = postedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    /// <summary>Tenant içinde artan, boşluksuz yevmiye numarası; kayıt saklanırken atanır (0 = henüz atanmadı).</summary>
    public long Number { get; private set; }

    public DateOnly EntryDate { get; }

    public string Description { get; }

    public JournalSource Source { get; }

    public string? SourceKey { get; }

    public Guid? SourceEventId { get; }

    public int SourceSeq { get; }

    public Guid? ReversesJournalId { get; }

    public IReadOnlyList<JournalLine> Lines { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset PostedAt { get; }

    /// <summary>Kur sözlüğü: para birimi → 1 birimin TRY karşılığı (TRY için 1). Satırdaki her para birimi için kur bulunmalıdır.</summary>
    public static Result<Journal> Post(
        Guid id, TenantId tenantId, DateOnly entryDate, string? description, JournalSource source, string? sourceKey, Guid? sourceEventId, int sourceSeq,
        IReadOnlyList<JournalLineDraft> lines, IReadOnlyDictionary<string, decimal> rates, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(rates);
        ArgumentNullException.ThrowIfNull(audit);
        var text = description?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaxDescriptionLength)
        {
            return AccountingErrors.InvalidDescription;
        }

        if (lines.Count < 2)
        {
            return AccountingErrors.TooFewLines;
        }

        if (lines.Count > MaxLines)
        {
            return AccountingErrors.TooManyLines;
        }

        var built = new List<JournalLine>(lines.Count);
        foreach (var line in lines)
        {
            var currency = line.Currency?.Trim().ToUpperInvariant();
            if (!SupportedCurrencies.IsSupported(currency))
            {
                return AccountingErrors.UnsupportedCurrency;
            }

            if (line.Amount == 0 || decimal.Round(line.Amount, 2) != line.Amount || (line.Memo?.Length ?? 0) > MaxMemoLength)
            {
                return AccountingErrors.InvalidAmount;
            }

            if (string.IsNullOrWhiteSpace(line.AccountCode))
            {
                return AccountingErrors.AccountNotFound;
            }

            if (!rates.TryGetValue(currency!, out var rate) || rate <= 0)
            {
                return AccountingErrors.RateMissing;
            }

            built.Add(new JournalLine(line.AccountCode.Trim(), currency!, line.Amount, rate, TryOf(line.Amount, rate), line.Memo?.Trim()));
        }

        if (built.GroupBy(l => l.Currency).Any(g => g.Sum(l => l.Amount) != 0))
        {
            return AccountingErrors.Unbalanced;
        }

        if (!BalanceTry(built))
        {
            return AccountingErrors.Unbalanced;
        }

        return new Journal(id, tenantId, 0, entryDate, text, source, sourceKey, sourceEventId, sourceSeq, null, built, audit, at);
    }

    /// <summary>Orijinal yevmiyenin satırlarını işaret değiştirerek (aynı kurlarla) ters kayıt kurar. Ters kayıt tekrar ters çevrilemez.</summary>
    public static Result<Journal> ReverseOf(Journal original, Guid id, DateOnly entryDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(audit);
        if (original.Source == JournalSource.Reversal)
        {
            return AccountingErrors.CannotReverseReversal;
        }

        var lines = original.Lines.Select(l => l with { Amount = -l.Amount, TryAmount = -l.TryAmount }).ToList();
        var description = $"Ters kayıt: yevmiye {original.Number}";
        return new Journal(id, original.TenantId, 0, entryDate, description, JournalSource.Reversal, null, null, 0, original.Id, lines, audit, at);
    }

    public static Journal Restore(
        Guid id, TenantId tenantId, long number, DateOnly entryDate, string description, JournalSource source, string? sourceKey, Guid? sourceEventId,
        int sourceSeq, Guid? reversesJournalId, IReadOnlyList<JournalLine> lines, AuditContext audit, DateTimeOffset postedAt) =>
        new(id, tenantId, number, entryDate, description, source, sourceKey, sourceEventId, sourceSeq, reversesJournalId, lines, audit, postedAt);

    /// <summary>
    /// TRY karşılığı satır başına yuvarlandığı için yabancı para satırlarının toplamı 0,01 kadar sapabilir. Fark, yevmiye başına TRY toplamı sıfır
    /// olacak şekilde yabancı para satırlarından en büyük TRY tutarlı olana (işareti bozmayan) yazılır; TRY satırları ve para birimi tutarları değişmez.
    /// Böylece mizan/bilanço TRY tarafı da her zaman dengelidir (DB aynı kuralı denetler).
    /// </summary>
    private static bool BalanceTry(List<JournalLine> lines)
    {
        var difference = -lines.Sum(l => l.TryAmount);
        if (difference == 0)
        {
            return true;
        }

        var candidates = Enumerable.Range(0, lines.Count)
            .Where(i => lines[i].Currency != SupportedCurrencies.Base)
            .OrderByDescending(i => Math.Abs(lines[i].TryAmount)).ThenBy(i => i);
        foreach (var i in candidates)
        {
            var adjusted = lines[i].TryAmount + difference;
            if ((lines[i].Amount > 0 && adjusted >= 0) || (lines[i].Amount < 0 && adjusted <= 0))
            {
                lines[i] = lines[i] with { TryAmount = adjusted };
                return true;
            }
        }

        return false;
    }

    public static decimal TryOf(decimal amount, decimal rate) => Math.Round(amount * rate, 2, MidpointRounding.AwayFromZero);

    public void AssignNumber(long number)
    {
        if (Number != 0)
        {
            throw new InvalidOperationException("Yevmiye numarası bir kez atanır.");
        }

        Number = number;
    }

    /// <summary>Aynı istemci kimliğiyle gelen tekrar isteğin içeriği bu kayıtla aynı mı (satır sırası önemsiz).</summary>
    public bool IsSameRequest(DateOnly entryDate, string? description, IReadOnlyList<JournalLineDraft> drafts)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        static string Key(string account, string currency, decimal amount, string? memo) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{account.Trim()}|{currency.Trim().ToUpperInvariant()}|{amount}|{memo?.Trim()}");

        var mine = Lines.Select(l => Key(l.AccountCode, l.Currency, l.Amount, l.Memo)).Order(StringComparer.Ordinal);
        var theirs = drafts.Select(d => Key(d.AccountCode, d.Currency, d.Amount, d.Memo)).Order(StringComparer.Ordinal);
        return EntryDate == entryDate && Description == description?.Trim() && mine.SequenceEqual(theirs, StringComparer.Ordinal);
    }
}
