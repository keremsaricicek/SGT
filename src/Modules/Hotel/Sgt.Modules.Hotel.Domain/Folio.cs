using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum FolioStatus
{
    Open,
    Closed,
}

/// <summary>Kalem (borç) ve ödeme (alacak) türleri (Spec 042 KK1, KK3).</summary>
public enum FolioEntryKind
{
    RoomCharge,
    FoodBeverage,
    Spa,
    MeetingRoom,
    Laundry,
    Other,
    Cash,
    Card,
    BankTransfer,
    Comp,

    /// <summary>Folio bakiyesinin cari hesaba (şirket) aktarılması (Spec 062). Ödeme türüdür; yalnız cari aktarım komutuyla yazılır, kasa hareketi üretmez.</summary>
    CityLedger,
}

public enum EntryDirection
{
    Debit,
    Credit,
}

public static class FolioKinds
{
    public static bool IsCharge(FolioEntryKind kind) => kind <= FolioEntryKind.Other;

    public static bool IsPayment(FolioEntryKind kind) => !IsCharge(kind);

    /// <summary>Elle girilebilen kalem türleri; oda ücreti yalnız gece posta işiyle yazılır.</summary>
    public static bool IsManualCharge(FolioEntryKind kind) => IsCharge(kind) && kind != FolioEntryKind.RoomCharge;
}

/// <summary>
/// Folio defteri satırı (append-only). Tutar folio para biriminde, her zaman pozitiftir; yön Direction ile verilir. Ters satır orijinale bağlıdır ve karşı yöndedir.
/// Original/Rate: farklı para biriminde alınan ödeme veya çevrilen kalemin özgün tutarı ve kullanılan çapraz kur.
/// </summary>
public sealed record FolioEntry(
    Guid Id, FolioEntryKind Kind, EntryDirection Direction, Money Amount, decimal TaxRatePercent, string Description, DateOnly? NightDate, Guid? SourceId, Guid? ReversesEntryId,
    bool IsDeposit, Money? Original, decimal? Rate, Guid? PlayerId, AuditContext Audit, DateTimeOffset At, Guid? TransferredFromEntryId = null)
{
    public bool IsReversal => ReversesEntryId is not null;

    public bool IsCharge => FolioKinds.IsCharge(Kind);

    /// <summary>Borç pozitif, alacak negatif.</summary>
    public decimal NetAmount => Direction == EntryDirection.Debit ? Amount.Amount : -Amount.Amount;

    /// <summary>Kalemin (ödeme değil) işaretli vergisi: borçta +, ters kayıtta −.</summary>
    public decimal Tax => IsCharge ? Math.Sign(NetAmount) * HotelRules.TaxOf(Amount.Amount, TaxRatePercent) : 0m;
}

/// <summary>Düzeltme (ters kayıt) isteği; dört göz: onaylayan isteyenden farklı olmalı (Spec 042 KK5).</summary>
public sealed class FolioReversalRequest
{
    private FolioReversalRequest(Guid id, Guid entryId, string note, FourEyesDecision decision, DateTimeOffset requestedAt, AuditContext requestAudit, AuditContext? decisionAudit)
    {
        Id = id;
        EntryId = entryId;
        Note = note;
        Decision = decision;
        RequestedAt = requestedAt;
        RequestAudit = requestAudit;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public Guid EntryId { get; }

    /// <summary>Serbest metin: kişisel/sağlık verisi yazılmaz.</summary>
    public string Note { get; }

    public FourEyesDecision Decision { get; }

    public DateTimeOffset RequestedAt { get; }

    public AuditContext RequestAudit { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static FolioReversalRequest Create(Guid id, Guid entryId, string note, AuditContext audit, DateTimeOffset at) =>
        new(id, entryId, note, FourEyesDecision.Request(audit.Actor), at, audit, null);

    public static FolioReversalRequest Restore(
        Guid id, Guid entryId, string note, FourEyesDecision decision, DateTimeOffset requestedAt, AuditContext requestAudit, AuditContext? decisionAudit) =>
        new(id, entryId, note, decision, requestedAt, requestAudit, decisionAudit);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return decided;
    }
}

/// <summary>
/// Konaklama folio'su (Spec 042). Defter append-only'dir; düzeltme yalnız orijinale bağlı, tek seferlik, dört gözlü ters satırla yapılır.
/// FolioId = ReservationId. Borç ve alacak toplamları satırlardan türetilir; kapalı folioda borç = alacak.
/// </summary>
public sealed class Folio
{
    public const int MaxDescription = 200;

    private readonly List<FolioEntry> _entries = [];
    private readonly List<FolioReversalRequest> _reversals = [];
    private readonly List<FolioEntry> _newEntries = [];
    private readonly List<HotelChange> _pending = [];

    private Folio(Guid id, TenantId tenantId, string currency, FolioStatus status, UserId openedBy, DateTimeOffset openedAt, Guid? reservationId = null, int window = 1, string? label = null)
    {
        Id = id;
        ReservationId = reservationId ?? id;
        Window = window;
        Label = label;
        TenantId = tenantId;
        Currency = currency;
        Status = status;
        OpenedBy = openedBy;
        OpenedAt = openedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    /// <summary>Folionun ait olduğu konaklama; ana folioda (pencere 1) folio kimliğiyle aynıdır.</summary>
    public Guid ReservationId { get; }

    /// <summary>Pencere numarası: 1 ana folio, 2–4 bölünmüş folio (Spec 062).</summary>
    public int Window { get; }

    /// <summary>Bölünmüş folionun etiketi (ör. "Şirket"); kişisel veri yazılmaz.</summary>
    public string? Label { get; }

    public string Currency { get; }

    public FolioStatus Status { get; private set; }

    public UserId OpenedBy { get; }

    public DateTimeOffset OpenedAt { get; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public UserId? ClosedBy { get; private set; }

    public IReadOnlyList<FolioEntry> Entries => _entries;

    public IReadOnlyList<FolioReversalRequest> Reversals => _reversals;

    /// <summary>Bu işlemde eklenen satırlar (UnitOfWork yazar ve olay üretir).</summary>
    public IReadOnlyList<FolioEntry> NewEntries => _newEntries;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public bool IsOpen => Status == FolioStatus.Open;

    public decimal DebitTotal => _entries.Where(e => e.Direction == EntryDirection.Debit).Sum(e => e.Amount.Amount);

    public decimal CreditTotal => _entries.Where(e => e.Direction == EntryDirection.Credit).Sum(e => e.Amount.Amount);

    /// <summary>Borç − alacak: ödenmesi gereken tutar (negatifse müşteri alacaklı).</summary>
    public decimal Balance => DebitTotal - CreditTotal;

    public decimal TaxTotal => _entries.Sum(e => e.Tax);

    public const int MaxWindows = 4;

    public static Folio Open(Guid id, TenantId tenantId, string currency, AuditContext audit, DateTimeOffset at, Guid? reservationId = null, int window = 1, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var folio = new Folio(id, tenantId, currency, FolioStatus.Open, audit.Actor, at, reservationId, window, label);
        folio._pending.Add(HotelChange.Of("Opened", window == 1 ? $"{currency}" : $"{currency} pencere {window} {label}", audit, at));
        return folio;
    }

    public static Folio Restore(
        Guid id, TenantId tenantId, string currency, FolioStatus status, UserId openedBy, DateTimeOffset openedAt, DateTimeOffset? closedAt, UserId? closedBy,
        IEnumerable<FolioEntry> entries, IEnumerable<FolioReversalRequest> reversals, Guid? reservationId = null, int window = 1, string? label = null)
    {
        var folio = new Folio(id, tenantId, currency, status, openedBy, openedAt, reservationId, window, label) { ClosedAt = closedAt, ClosedBy = closedBy };
        folio._entries.AddRange(entries);
        folio._reversals.AddRange(reversals);
        return folio;
    }

    public FolioEntry? FindEntry(Guid entryId) => _entries.Find(e => e.Id == entryId);

    public FolioReversalRequest? FindReversal(Guid requestId) => _reversals.Find(r => r.Id == requestId);

    public FolioEntry? FindBySource(Guid sourceId) => _entries.Find(e => e.SourceId == sourceId && !e.IsReversal);

    /// <summary>Alınmış depozito toplamı: düzeltilmemiş (ters kaydı olmayan) depozito ödemeleri (Spec 068 garanti kuralı).</summary>
    public decimal DepositTotal => _entries.Where(e => e.IsDeposit && !e.IsReversal && e.Direction == EntryDirection.Credit && !_entries.Exists(r => r.ReversesEntryId == e.Id)).Sum(e => e.Amount.Amount);

    public bool HasNight(DateOnly night) => _entries.Exists(e => e.NightDate == night && !e.IsReversal);

    /// <summary>Kalem ekler (Spec 042 KK1). Tutar folio para biriminde; yabancı para çevrimi çağıranın işidir ve Original/Rate ile saklanır.</summary>
    public Result<FolioEntry> PostCharge(
        Guid entryId, FolioEntryKind kind, Money amount, decimal taxRatePercent, string description, DateOnly? nightDate, Guid? sourceId, Money? original, decimal? rate,
        AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        if (!Enum.IsDefined(kind) || !FolioKinds.IsCharge(kind))
        {
            return HotelErrors.InvalidEntryKind;
        }

        var text = (description ?? string.Empty).Trim();
        if (text.Length is 0 or > MaxDescription)
        {
            return HotelErrors.InvalidDescription;
        }

        if (amount.Currency != Currency || !HotelRules.IsAmount(amount.Amount))
        {
            return HotelErrors.InvalidAmount;
        }

        if (!HotelRules.IsTaxRate(taxRatePercent))
        {
            return HotelErrors.InvalidTaxRate;
        }

        var entry = new FolioEntry(entryId, kind, EntryDirection.Debit, amount, taxRatePercent, text, nightDate, sourceId, null, false, original, rate, null, audit, at);
        Append(entry, "ChargePosted", $"{kind} {amount.Amount} {Currency}");
        return entry;
    }

    /// <summary>Ödeme alır (Spec 042 KK3–KK4). Depozito dışında ödeme kalan bakiyeyi aşamaz. Comp için oyuncu zorunlu.</summary>
    public Result<FolioEntry> TakePayment(
        Guid entryId, FolioEntryKind method, Money amount, bool isDeposit, Money? original, decimal? rate, Guid? playerId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        if (!Enum.IsDefined(method) || !FolioKinds.IsPayment(method) || method == FolioEntryKind.CityLedger)
        {
            return HotelErrors.InvalidEntryKind;
        }

        if (amount.Currency != Currency || !HotelRules.IsAmount(amount.Amount) || (method == FolioEntryKind.Comp) != (playerId is not null) || (isDeposit && method == FolioEntryKind.Comp))
        {
            return HotelErrors.InvalidPayment;
        }

        if (!isDeposit && amount.Amount > Balance)
        {
            return HotelErrors.OverPayment;
        }

        var entry = new FolioEntry(entryId, method, EntryDirection.Credit, amount, 0m, isDeposit ? "Depozito" : "Ödeme", null, null, null, isDeposit, original, rate, playerId, audit, at);
        Append(entry, isDeposit ? "DepositTaken" : "PaymentTaken", $"{method} {amount.Amount} {Currency}");
        return entry;
    }

    /// <summary>Düzeltme isteği açar (Spec 042 KK5).</summary>
    public Result RequestReversal(Guid requestId, Guid entryId, string note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500)
        {
            return HotelErrors.NoteRequired;
        }

        var entry = FindEntry(entryId);
        if (entry is null)
        {
            return HotelErrors.EntryNotFound;
        }

        if (entry.IsReversal || entry.Kind == FolioEntryKind.CityLedger || _entries.Exists(e => e.ReversesEntryId == entryId) || _reversals.Exists(r => r.EntryId == entryId && r.Decision.IsPending))
        {
            return HotelErrors.EntryNotReversible;
        }

        _reversals.Add(FolioReversalRequest.Create(requestId, entryId, note.Trim(), audit, at));
        _pending.Add(HotelChange.Of("ReversalRequested", $"{requestId} kalem {entryId}", audit, at));
        return Result.Success();
    }

    /// <summary>Başka bir kullanıcı karar verir. Onayda orijinale bağlı, karşı yönde ters satır eklenir.</summary>
    public Result DecideReversal(Guid requestId, bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var request = FindReversal(requestId);
        if (request is null)
        {
            return HotelErrors.ReversalNotFound;
        }

        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        var decided = request.Decide(approve, audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (approve)
        {
            var original = FindEntry(request.EntryId)!;
            var reversal = original with
            {
                Id = Guid.NewGuid(), Direction = original.Direction == EntryDirection.Debit ? EntryDirection.Credit : EntryDirection.Debit, ReversesEntryId = original.Id,
                NightDate = null, SourceId = null, IsDeposit = false, TransferredFromEntryId = null, Audit = audit, At = at,
            };
            Append(reversal, original.IsCharge ? "ChargeReversed" : "PaymentReversed", $"{original.Kind} {original.Amount.Amount} {Currency} kalem {original.Id}");
        }

        _pending.Add(HotelChange.Of(approve ? "ReversalApproved" : "ReversalRejected", $"{requestId} kalem {request.EntryId}", audit, at));
        return Result.Success();
    }

    /// <summary>
    /// Kalemi başka folioya aktarmanın çıkış yarısı (Spec 062): orijinale bağlı, karşı yönde satır (tek seferlik; DB tekil indeksi). Satış kaynaklı (SourceId), ters kayıt,
    /// zaten düzeltilmiş/aktarılmış ve bekleyen düzeltmesi olan kalem aktarılamaz. Gelir tanıması orijinal kalemde kalır (muhasebe aktarımı ayrıca saymaz).
    /// </summary>
    public Result<FolioEntry> TransferOut(Guid outEntryId, Guid entryId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        var original = FindEntry(entryId);
        if (original is null)
        {
            return HotelErrors.EntryNotFound;
        }

        if (!original.IsCharge || original.IsReversal || original.SourceId is not null || _entries.Exists(e => e.ReversesEntryId == entryId)
            || _reversals.Exists(r => r.EntryId == entryId && r.Decision.IsPending))
        {
            return HotelErrors.TransferNotAllowed;
        }

        var outEntry = original with
        {
            Id = outEntryId, Direction = EntryDirection.Credit, ReversesEntryId = original.Id, NightDate = null, SourceId = null, IsDeposit = false, TransferredFromEntryId = null,
            Audit = audit, At = at,
        };
        Append(outEntry, "ChargeTransferredOut", $"{original.Kind} {original.Amount.Amount} {Currency} kalem {original.Id}");
        return outEntry;
    }

    /// <summary>Aktarımın giriş yarısı: kaynak kalemle aynı tür, tutar ve vergi oranıyla borç satırı; kaynak kaleme bağlıdır (tek seferlik).</summary>
    public Result<FolioEntry> ReceiveTransfer(Guid entryId, FolioEntry source, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        if (source.Amount.Currency != Currency)
        {
            return HotelErrors.TransferTargetInvalid;
        }

        var text = source.Description.Length > MaxDescription ? source.Description[..MaxDescription] : source.Description;
        var entry = new FolioEntry(entryId, source.Kind, EntryDirection.Debit, source.Amount, source.TaxRatePercent, text, null, null, null, false, null, null, null, audit, at, source.Id);
        Append(entry, "ChargeTransferredIn", $"{source.Kind} {source.Amount.Amount} {Currency} kalem {source.Id}");
        return entry;
    }

    /// <summary>Kalan borcu cari hesaba aktarır (Spec 062): bakiye tutarında CityLedger ödeme satırı; kasa hareketi değildir. Bakiye borçlu olmalıdır.</summary>
    public Result<FolioEntry> TransferToCityLedger(Guid entryId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        if (_reversals.Exists(r => r.Decision.IsPending))
        {
            return HotelErrors.ReversalPending;
        }

        if (Balance <= 0m)
        {
            return HotelErrors.CityLedgerNothingToTransfer;
        }

        var entry = new FolioEntry(entryId, FolioEntryKind.CityLedger, EntryDirection.Credit, Money.Of(Balance, Currency), 0m, "Cari hesap", null, null, null, false, null, null, null, audit, at);
        Append(entry, "CityLedgerTransferred", $"{Balance} {Currency}");
        return entry;
    }

    /// <summary>Folio'yu kapatır: bakiye sıfır ve bekleyen düzeltme yok (Spec 042 KK7).</summary>
    public Result Close(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return HotelErrors.FolioClosed;
        }

        if (_reversals.Exists(r => r.Decision.IsPending))
        {
            return HotelErrors.ReversalPending;
        }

        if (Balance != 0m)
        {
            return HotelErrors.FolioNotSettled;
        }

        Status = FolioStatus.Closed;
        ClosedAt = at;
        ClosedBy = audit.Actor;
        _pending.Add(HotelChange.Of("Closed", $"borç {DebitTotal} alacak {CreditTotal} vergi {TaxTotal} {Currency}", audit, at));
        return Result.Success();
    }

    public void ClearPending()
    {
        _pending.Clear();
        _newEntries.Clear();
    }

    private void Append(FolioEntry entry, string kind, string detail)
    {
        _entries.Add(entry);
        _newEntries.Add(entry);
        _pending.Add(new HotelChange(entry.Id, kind, detail, entry.Audit, entry.At));
    }
}
