using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Masa işleminin ek alanları. Expected yalnız drop sayımında (pit'in bildirdiği beklenen nakit), ReversesId yalnız drop düzeltmesinde,
/// DropSessionId drop sayımı ve düzeltmesinde dolar. VarianceFlagged: sayım farkı eşik ve üstü (Spec 056 KK4).
/// </summary>
public sealed record TableDetails(string TableCode, Guid? DropSessionId, Guid? ReversesId, bool VarianceFlagged, IReadOnlyList<DrawerAmount> Expected);

/// <summary>Masanın GamingFloor'dan okunan durumu ve defterden türeyen chip/plak stoğu; onayda yeniden okunur.</summary>
public sealed record TableContext(string Code, string Currency, bool IsActive, bool IsOpen, TableStock Stock);

/// <summary>Masa defter stoğu (fill − credit), araç ve para birimi bazında.</summary>
public sealed class TableStock(IReadOnlyDictionary<(Instrument Instrument, string Currency), decimal> balances)
{
    public static TableStock Empty { get; } = new(new Dictionary<(Instrument, string), decimal>());

    public decimal Balance(Instrument instrument, string currency) => balances.TryGetValue((instrument, currency), out var a) ? a : 0m;
}

/// <summary>Drop sayım farkı eşikleri (tesis ayarı henüz yok; güvenli sabit varsayılan, para birimi başına mutlak fark).</summary>
public static class DropVariancePolicy
{
    public static decimal Threshold(string currency) => currency == "TRY" ? 1_000m : 25m;

    public static bool IsFlagged(string currency, decimal variance) => Math.Abs(variance) >= Threshold(currency);
}

public sealed partial class VaultOperation
{
    private bool CeilingApplies => Kind is not (VaultOperationKind.Count or VaultOperationKind.TableDrop or VaultOperationKind.TableDropCorrection);

    /// <summary>
    /// Masa fill (ana kasa → masa) veya credit (masa → ana kasa) isteği. Her zaman dört gözlüdür. Yalnız chip/plak, masa para biriminde; masa açık ve aktif olmalıdır.
    /// Credit masa defter stoğunu aşamaz. Defter: kaynak −, hedef +; onayda masa, stok, ana kasa ve tavan yeniden okunur.
    /// </summary>
    public static Result<VaultOperation> RequestTableMovement(
        Guid id, Vault vault, VaultOperationKind kind, TableContext table, IEnumerable<DrawerAmount> lines, string? note, VaultPolicy policy,
        AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        if (kind is not (VaultOperationKind.TableFill or VaultOperationKind.TableCredit))
        {
            return FinanceErrors.InvalidInstrument;
        }

        var normalized = NormalizeTableLines(lines, requireValidMovementInstrument: true);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        if (normalized.Value.Any(policy.IsAboveCeiling))
        {
            return FinanceErrors.AmountAboveCeiling;
        }

        var check = CheckMovementTable(table, normalized.Value);
        if (check.IsFailure)
        {
            return check.Error;
        }

        return NewTableOperation(id, vault, kind, normalized.Value, note, new TableDetails(table.Code, null, null, false, []), table, audit, at);
    }

    /// <summary>
    /// Drop kutusu sayımı: Lines sayılan nakit (para birimi başına &gt; 0), Expected pit'in bildirdiği beklenen nakit (≥ 0, aynı para birimleri).
    /// Fark eşik ve üstündeyse işaretlenir. Her zaman dört gözlüdür; onayda sayılan nakit ana kasaya girer.
    /// </summary>
    public static Result<VaultOperation> RequestDropCount(
        Guid id, Vault vault, Guid dropSessionId, string tableCode, IEnumerable<DrawerAmount> counted, IEnumerable<DrawerAmount> expected, string? note,
        AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(audit);
        var normalized = NormalizeTableLines(counted, requireValidMovementInstrument: false);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        if (normalized.Value.Any(l => l.Instrument != Instrument.Cash))
        {
            return FinanceErrors.DropCashOnly;
        }

        var exp = expected?.Select(e => e with { Currency = e.Currency?.Trim().ToUpperInvariant() ?? string.Empty }).OrderBy(e => e.Instrument).ThenBy(e => e.Currency, StringComparer.Ordinal).ToList() ?? [];
        if (exp.Count != normalized.Value.Count || exp.Where((e, i) => e.Instrument != Instrument.Cash || e.Currency != normalized.Value[i].Currency).Any()
            || exp.Any(e => !CageAmounts.IsValidNonNegative(e.Amount)))
        {
            return FinanceErrors.DropExpectedMismatch;
        }

        var flagged = normalized.Value.Select((l, i) => DropVariancePolicy.IsFlagged(l.Currency, l.Amount - exp[i].Amount)).Any(f => f);
        return NewTableOperation(
            id, vault, VaultOperationKind.TableDrop, normalized.Value, note, new TableDetails(NormalizeCode(tableCode), dropSessionId, null, flagged, exp), null, audit, at);
    }

    /// <summary>Onaylı drop sayımının ters kaydı: aynı satırlar ters yönde. Orijinal tek seferlik düzeltilir (kısmi tekil indeks); dört gözlüdür.</summary>
    public static Result<VaultOperation> RequestDropCorrection(
        Guid id, Vault vault, VaultOperation original, string? note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(audit);
        if (original.Kind != VaultOperationKind.TableDrop || original.Table is null || original.TenantId != vault.TenantId)
        {
            return FinanceErrors.VaultOperationNotFound;
        }

        if (original.Decision.Status != DecisionStatus.Approved)
        {
            return FinanceErrors.DropNotApproved;
        }

        var details = new TableDetails(original.Table.TableCode, original.Table.DropSessionId, original.Id, false, []);
        return NewTableOperation(id, vault, VaultOperationKind.TableDropCorrection, original.Lines.ToList(), note, details, null, audit, at);
    }

    /// <summary>Aynı anahtarla gelen yeni masa isteğinin ilk istekle aynı olup olmadığı.</summary>
    public bool IsSameTableRequest(VaultOperationKind kind, string tableCode, Guid? dropSessionId, Guid? reversesId, IEnumerable<DrawerAmount> lines, IEnumerable<DrawerAmount> expected, string? note)
    {
        var normalized = NormalizeTableLines(lines, requireValidMovementInstrument: false);
        var exp = expected?.Select(e => e with { Currency = e.Currency?.Trim().ToUpperInvariant() ?? string.Empty }).OrderBy(e => e.Instrument).ThenBy(e => e.Currency, StringComparer.Ordinal).ToList() ?? [];
        return Kind == kind && Table is { } t && t.TableCode == NormalizeCode(tableCode) && t.DropSessionId == dropSessionId && t.ReversesId == reversesId
            && string.Equals(Note, note?.Trim(), StringComparison.Ordinal) && normalized.IsSuccess && normalized.Value.Count == _lines.Count
            && normalized.Value.All(_lines.Contains) && t.Expected.Count == exp.Count && exp.All(t.Expected.Contains);
    }

    public static string NormalizeCode(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    private static Result<VaultOperation> NewTableOperation(
        Guid id, Vault vault, VaultOperationKind kind, IReadOnlyList<DrawerAmount> lines, string? note, TableDetails details, TableContext? table, AuditContext audit,
        DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return FinanceErrors.NoteRequired;
        }

        var operation = new VaultOperation(
            id, vault.TenantId, kind, null, lines, note.Trim(), audit, at, true, FourEyesDecision.Request(audit.Actor), null)
        {
            Table = details,
        };

        // İstek anında da kaynak yetmeli; ikinci göz onayda yeniden okur.
        var plan = operation.PlanTable(vault, table);
        if (plan.IsFailure)
        {
            return plan.Error;
        }

        operation.Record(VaultChangeKind.Requested, audit, at);
        return operation;
    }

    private static Result CheckMovementTable(TableContext table, IReadOnlyList<DrawerAmount> lines)
    {
        if (!table.IsActive)
        {
            return FinanceErrors.TableInactive;
        }

        if (!table.IsOpen)
        {
            return FinanceErrors.TableNotOpenForMovement;
        }

        return lines.Any(l => l.Currency != table.Currency) ? FinanceErrors.TableCurrencyMismatch : Result.Success();
    }

    private static Result<IReadOnlyList<DrawerAmount>> NormalizeTableLines(IEnumerable<DrawerAmount>? lines, bool requireValidMovementInstrument)
    {
        var list = lines?.Select(l => l with { Currency = l.Currency?.Trim().ToUpperInvariant() ?? string.Empty }).ToList() ?? [];
        if (list.Count == 0 || list.GroupBy(l => (l.Instrument, l.Currency)).Any(g => g.Count() > 1))
        {
            return FinanceErrors.LinesRequired;
        }

        if (list.Any(l => !SupportedCurrencies.IsSupported(l.Currency)))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (list.Any(l => !CageAmounts.IsValidPositive(l.Amount)))
        {
            return FinanceErrors.InvalidAmount;
        }

        if (requireValidMovementInstrument && list.Any(l => l.Instrument == Instrument.Cash))
        {
            return FinanceErrors.TableInstrumentInvalid;
        }

        return list.OrderBy(l => l.Instrument).ThenBy(l => l.Currency, StringComparer.Ordinal).ToList();
    }

    private Result<PostingPlan> PlanTable(Vault vault, TableContext? table)
    {
        var details = Table ?? throw new InvalidOperationException("Masa işleminin ayrıntısı yok.");
        var code = details.TableCode;
        if (Kind is VaultOperationKind.TableFill or VaultOperationKind.TableCredit)
        {
            if (table is null || table.Code != code)
            {
                return FinanceErrors.TableNotFound;
            }

            var check = CheckMovementTable(table, _lines);
            if (check.IsFailure)
            {
                return check.Error;
            }

            if (Kind == VaultOperationKind.TableCredit && _lines.Any(l => table.Stock.Balance(l.Instrument, l.Currency) < l.Amount))
            {
                return FinanceErrors.TableStockInsufficient;
            }
        }

        var entries = new List<VaultLedgerEntry>();
        foreach (var l in _lines)
        {
            switch (Kind)
            {
                case VaultOperationKind.TableFill:
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, -l.Amount));
                    entries.Add(new(LedgerAccount.Table, null, l.Instrument, l.Currency, l.Amount, code));
                    break;
                case VaultOperationKind.TableCredit:
                    entries.Add(new(LedgerAccount.Table, null, l.Instrument, l.Currency, -l.Amount, code));
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, l.Amount));
                    break;
                case VaultOperationKind.TableDrop:
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, l.Amount));
                    entries.Add(new(LedgerAccount.Drop, null, l.Instrument, l.Currency, -l.Amount, code));
                    break;
                default:
                    entries.Add(new(LedgerAccount.Vault, null, l.Instrument, l.Currency, -l.Amount));
                    entries.Add(new(LedgerAccount.Drop, null, l.Instrument, l.Currency, l.Amount, code));
                    break;
            }
        }

        var vaultCheck = vault.CanApply(entries);
        if (vaultCheck.IsFailure)
        {
            return vaultCheck.Error;
        }

        IReadOnlyList<VaultCountResult> results = Kind == VaultOperationKind.TableDrop
            ? _lines.Select(l => new VaultCountResult(l.Instrument, l.Currency, details.Expected.Single(e => e.Instrument == l.Instrument && e.Currency == l.Currency).Amount, l.Amount)).ToList()
            : [];
        return new PostingPlan(entries, results);
    }
}
