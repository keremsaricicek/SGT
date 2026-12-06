using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

public enum InvoiceKind
{
    Invoice,
    Receipt,
}

/// <summary>Fatura/makbuz satırı (kalem türü ve vergi oranı başına toplam). Tutarlar brüttür; Net = Gross − Tax.</summary>
public sealed record InvoiceLine(int No, string Kind, string Description, int Quantity, decimal Gross, decimal TaxRatePercent, decimal Tax)
{
    public decimal Net => Gross - Tax;
}

/// <summary>
/// Fatura veya makbuz (Spec 061). Değişmez kayıt: folio kalemlerinin kesim anındaki anlık görüntüsü. Numara tenant + seri (tür-yıl) kapsamında boşluksuz artar
/// (<see cref="Assign"/>; sayaç aynı işlemde artırılır, işlem geri alınırsa numara boşa çıkmaz). Düzeltme yeni belgeyle yapılır, belge silinmez/değişmez.
/// </summary>
public sealed class Invoice
{
    public const int MaxBillToName = 200;

    private readonly List<InvoiceLine> _lines = [];
    private readonly List<HotelChange> _pending = [];

    private Invoice(
        Guid id, TenantId tenantId, InvoiceKind kind, Guid folioId, Guid reservationId, Guid? paymentEntryId, string currency, string billToName, string? billToTaxNo,
        DateOnly businessDate, DateTimeOffset issuedAt, AuditContext audit)
    {
        Id = id;
        TenantId = tenantId;
        Kind = kind;
        FolioId = folioId;
        ReservationId = reservationId;
        PaymentEntryId = paymentEntryId;
        Currency = currency;
        BillToName = billToName;
        BillToTaxNo = billToTaxNo;
        BusinessDate = businessDate;
        IssuedAt = issuedAt;
        Audit = audit;
        Series = SeriesFor(kind, businessDate.Year);
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public InvoiceKind Kind { get; }

    public string Series { get; }

    public long Sequence { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public Guid FolioId { get; }

    public Guid ReservationId { get; }

    /// <summary>Makbuzda: makbuzu kesilen ödeme satırı.</summary>
    public Guid? PaymentEntryId { get; }

    public string Currency { get; }

    /// <summary>Fatura unvanı (şirket/kişi); serbest metin, kişisel veri olabilir: anonimleştirme/imha listesine girer.</summary>
    public string BillToName { get; }

    public string? BillToTaxNo { get; }

    public DateOnly BusinessDate { get; }

    public DateTimeOffset IssuedAt { get; }

    public AuditContext Audit { get; }

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    public decimal Gross => _lines.Sum(l => l.Gross);

    public decimal Tax => _lines.Sum(l => l.Tax);

    public decimal Net => Gross - Tax;

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public bool IsNumbered => Sequence > 0;

    public static string SeriesFor(InvoiceKind kind, int year) => (kind == InvoiceKind.Invoice ? "FAT-" : "MAK-") + year.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Kapalı folionun net kalemlerinden fatura hazırlar (numarasız). Tür ve vergi oranı başına bir satır; ters/aktarım çıkış satırları düşer.</summary>
    public static Result<Invoice> PrepareInvoice(Guid id, Folio folio, string? billToName, string? billToTaxNo, DateOnly businessDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(folio);
        ArgumentNullException.ThrowIfNull(audit);
        var bill = ValidateBillTo(billToName, billToTaxNo, required: true);
        if (bill.IsFailure)
        {
            return bill.Error;
        }

        if (folio.Status != FolioStatus.Closed)
        {
            return HotelErrors.FolioNotClosed;
        }

        var invoice = new Invoice(id, folio.TenantId, InvoiceKind.Invoice, folio.Id, folio.ReservationId, null, folio.Currency, bill.Value.Name, bill.Value.TaxNo, businessDate, at, audit);
        var groups = folio.Entries.Where(e => e.IsCharge)
            .GroupBy(e => (Kind: e.Kind.ToString(), e.TaxRatePercent))
            .OrderBy(g => g.Key.Kind, StringComparer.Ordinal).ThenBy(g => g.Key.TaxRatePercent);
        var no = 0;
        foreach (var g in groups)
        {
            var gross = g.Sum(e => e.NetAmount);
            var qty = Math.Max(0, g.Count(e => e.Direction == EntryDirection.Debit) - g.Count(e => e.Direction == EntryDirection.Credit));
            if (gross == 0m)
            {
                continue;
            }

            invoice._lines.Add(new InvoiceLine(++no, g.Key.Kind, g.Key.Kind, qty, gross, g.Key.TaxRatePercent, g.Sum(e => e.Tax)));
        }

        if (invoice._lines.Count == 0 || invoice.Gross <= 0m)
        {
            return HotelErrors.NothingToInvoice;
        }

        return invoice;
    }

    /// <summary>Bir ödeme satırı için makbuz hazırlar (numarasız): düzeltilmemiş Cash/Card/BankTransfer ödemesi.</summary>
    public static Result<Invoice> PrepareReceipt(Guid id, Folio folio, Guid paymentEntryId, string? billToName, DateOnly businessDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(folio);
        ArgumentNullException.ThrowIfNull(audit);
        var bill = ValidateBillTo(billToName, null, required: false);
        if (bill.IsFailure)
        {
            return bill.Error;
        }

        var payment = folio.FindEntry(paymentEntryId);
        if (payment is null)
        {
            return HotelErrors.EntryNotFound;
        }

        if (payment.IsCharge || payment.IsReversal || payment.Kind is not (FolioEntryKind.Cash or FolioEntryKind.Card or FolioEntryKind.BankTransfer)
            || folio.Entries.Any(e => e.ReversesEntryId == payment.Id))
        {
            return HotelErrors.ReceiptEntryInvalid;
        }

        var invoice = new Invoice(id, folio.TenantId, InvoiceKind.Receipt, folio.Id, folio.ReservationId, payment.Id, folio.Currency, bill.Value.Name, null, businessDate, at, audit);
        invoice._lines.Add(new InvoiceLine(1, payment.Kind.ToString(), payment.IsDeposit ? "Deposit" : "Payment", 1, payment.Amount.Amount, 0m, 0m));
        return invoice;
    }

    public static Invoice Restore(
        Guid id, TenantId tenantId, InvoiceKind kind, long sequence, Guid folioId, Guid reservationId, Guid? paymentEntryId, string currency, string billToName, string? billToTaxNo,
        DateOnly businessDate, DateTimeOffset issuedAt, AuditContext audit, IEnumerable<InvoiceLine> lines)
    {
        var invoice = new Invoice(id, tenantId, kind, folioId, reservationId, paymentEntryId, currency, billToName, billToTaxNo, businessDate, issuedAt, audit);
        invoice.Sequence = sequence;
        invoice.Number = $"{invoice.Series}-{sequence:D6}";
        invoice._lines.AddRange(lines);
        return invoice;
    }

    /// <summary>Aynı içerikli istek mi (idempotent tekrar için).</summary>
    public bool Matches(InvoiceKind kind, Guid folioId, Guid? paymentEntryId, string? billToName, string? billToTaxNo) =>
        Kind == kind && FolioId == folioId && PaymentEntryId == paymentEntryId && BillToName == (billToName ?? string.Empty).Trim() && (BillToTaxNo ?? string.Empty) == (billToTaxNo ?? string.Empty).Trim();

    /// <summary>Numarayı verir (sayaçtan). Bir kez çağrılır.</summary>
    public void Assign(long sequence)
    {
        if (IsNumbered)
        {
            throw new InvalidOperationException("Belge zaten numaralı.");
        }

        Sequence = sequence;
        Number = $"{Series}-{sequence:D6}";
        _pending.Add(HotelChange.Of(Kind == InvoiceKind.Invoice ? "InvoiceIssued" : "ReceiptIssued", $"{Number} {Gross} {Currency} folio {FolioId}", Audit, IssuedAt));
    }

    public void ClearPendingChanges() => _pending.Clear();

    private static Result<(string Name, string? TaxNo)> ValidateBillTo(string? name, string? taxNo, bool required)
    {
        var cleanName = (name ?? string.Empty).Trim();
        var cleanTax = string.IsNullOrWhiteSpace(taxNo) ? null : taxNo.Trim();
        if ((required && cleanName.Length == 0) || cleanName.Length > MaxBillToName || (cleanTax?.Length ?? 0) > 30)
        {
            return HotelErrors.InvoiceInvalid;
        }

        return (cleanName, cleanTax);
    }
}

/// <summary>
/// Otomatik gece denetimi kaydı (Spec 060): bir iş gününün kapanışı. Kayıt (tenant, iş günü) için tektir; tekrar çalıştırma yeni kayıt/etki üretmez.
/// </summary>
public sealed record NightAuditRun(Guid Id, TenantId TenantId, DateOnly BusinessDate, int StaysProcessed, int NightsPosted, int NoShows, AuditContext Audit, DateTimeOffset At);
