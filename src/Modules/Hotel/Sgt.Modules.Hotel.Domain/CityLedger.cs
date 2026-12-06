using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum CityLedgerEntryKind
{
    /// <summary>Folio bakiyesinin cariye aktarılması (borç: şirketten alacak).</summary>
    FolioTransfer,

    /// <summary>Şirketten tahsilat (alacak).</summary>
    Settlement,
}

/// <summary>Cari hesap defteri satırı (append-only). Tutar hesap para biriminde ve pozitiftir; yön Direction ile verilir.</summary>
public sealed record CityLedgerEntry(Guid Id, EntryDirection Direction, CityLedgerEntryKind Kind, Money Amount, Guid? FolioId, string? Method, AuditContext Audit, DateTimeOffset At);

/// <summary>
/// Cari hesap (city ledger) alacak hesabı (Spec 062): otel misafirinin hesabını şirkete yazdığında folio bakiyesi buraya aktarılır; şirket sonradan öder.
/// Defter append-only; bakiye = borç − alacak, satırlardan türetilir. Tahsilat bakiyeyi aşamaz. Muhasebe olayları Contracts üzerinden gider.
/// </summary>
public sealed class CityLedgerAccount
{
    private readonly List<CityLedgerEntry> _entries = [];
    private readonly List<CityLedgerEntry> _newEntries = [];
    private readonly List<HotelChange> _pending = [];

    private CityLedgerAccount(Guid id, TenantId tenantId, string code, string name, string currency)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        Name = name;
        Currency = currency;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Code { get; }

    /// <summary>Şirket unvanı; kişisel veri (gerçek kişi adı) yazılmaz.</summary>
    public string Name { get; }

    public string Currency { get; }

    public IReadOnlyList<CityLedgerEntry> Entries => _entries;

    public IReadOnlyList<CityLedgerEntry> NewEntries => _newEntries;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public decimal DebitTotal => _entries.Where(e => e.Direction == EntryDirection.Debit).Sum(e => e.Amount.Amount);

    public decimal CreditTotal => _entries.Where(e => e.Direction == EntryDirection.Credit).Sum(e => e.Amount.Amount);

    /// <summary>Şirketten alacak (borç − alacak).</summary>
    public decimal Balance => DebitTotal - CreditTotal;

    public static Result<CityLedgerAccount> Define(Guid id, TenantId tenantId, string code, string name, string currency, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanCode = HotelRules.Code(code, 20);
        if (cleanCode.IsFailure)
        {
            return cleanCode.Error;
        }

        var cleanName = HotelRules.Name(name);
        if (cleanName.IsFailure)
        {
            return cleanName.Error;
        }

        var cur = HotelRules.Currency(currency);
        if (cur.IsFailure)
        {
            return cur.Error;
        }

        var account = new CityLedgerAccount(id, tenantId, cleanCode.Value, cleanName.Value, cur.Value);
        account._pending.Add(HotelChange.Of("Defined", $"{account.Code} {account.Currency}", audit, at));
        return account;
    }

    public static CityLedgerAccount Restore(Guid id, TenantId tenantId, string code, string name, string currency, IEnumerable<CityLedgerEntry> entries)
    {
        var account = new CityLedgerAccount(id, tenantId, code, name, currency);
        account._entries.AddRange(entries);
        return account;
    }

    public CityLedgerEntry? FindEntry(Guid entryId) => _entries.Find(e => e.Id == entryId);

    /// <summary>Folio bakiyesinin aktarımı (borç). EntryId folio'daki CityLedger satırının kimliğidir (aynı anahtar).</summary>
    public Result<CityLedgerEntry> ReceiveTransfer(Guid entryId, Guid folioId, Money amount, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(audit);
        if (amount.Currency != Currency)
        {
            return HotelErrors.CityLedgerCurrencyMismatch;
        }

        if (!HotelRules.IsAmount(amount.Amount))
        {
            return HotelErrors.InvalidAmount;
        }

        var entry = new CityLedgerEntry(entryId, EntryDirection.Debit, CityLedgerEntryKind.FolioTransfer, amount, folioId, null, audit, at);
        Append(entry, "Transferred", $"{Code} {amount.Amount} {Currency} folio {folioId}");
        return entry;
    }

    /// <summary>Şirket tahsilatı (alacak): yalnız Card veya BankTransfer (nakit kasa akışı ayrı iştir); bakiyeyi aşamaz.</summary>
    public Result<CityLedgerEntry> Settle(Guid entryId, string method, Money amount, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(audit);
        if (method is not ("Card" or "BankTransfer"))
        {
            return HotelErrors.InvalidSettlementMethod;
        }

        if (amount.Currency != Currency)
        {
            return HotelErrors.CityLedgerCurrencyMismatch;
        }

        if (!HotelRules.IsAmount(amount.Amount))
        {
            return HotelErrors.InvalidAmount;
        }

        if (amount.Amount > Balance)
        {
            return HotelErrors.CityLedgerOverSettlement;
        }

        var entry = new CityLedgerEntry(entryId, EntryDirection.Credit, CityLedgerEntryKind.Settlement, amount, null, method, audit, at);
        Append(entry, "Settled", $"{Code} {method} {amount.Amount} {Currency}");
        return entry;
    }

    public void ClearPending()
    {
        _pending.Clear();
        _newEntries.Clear();
    }

    private void Append(CityLedgerEntry entry, string kind, string detail)
    {
        _entries.Add(entry);
        _newEntries.Add(entry);
        _pending.Add(new HotelChange(entry.Id, kind, detail, entry.Audit, entry.At));
    }
}
