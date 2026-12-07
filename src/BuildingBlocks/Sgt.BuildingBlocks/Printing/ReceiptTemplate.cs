namespace Sgt.BuildingBlocks.Printing;

public sealed record ReceiptLine(string Description, Money Amount);

/// <summary>Makbuz verisi. PayerName kişisel veridir: yalnız çağıranın açıkça verdiği kısa ad/rumuz, yoksa boş bırakılır.</summary>
public sealed record ReceiptData(string ReceiptNo, DateTimeOffset IssuedAt, string IssuedBy, string? PayerName, IReadOnlyList<ReceiptLine> Lines);

/// <summary>Genel makbuz şablonu (80 mm fiş). Para birimi başına bir toplam satırı; karışık para birimleri toplanmaz.</summary>
public static class ReceiptTemplate
{
    public const int MaxLines = 50;

    public static readonly Error Invalid = new("Printing.InvalidReceipt", "Makbuz numarası (en çok 40), düzenleyen ve ödeyen (en çok 100) ile 1-50 satır (açıklama en çok 200 + tutar) gerekir.");

    public static Result<PrintDocument> Build(ReceiptData data, string? locale)
    {
        ArgumentNullException.ThrowIfNull(data);
        var l = PrintLocale.Normalize(locale);
        if (string.IsNullOrWhiteSpace(data.ReceiptNo) || data.ReceiptNo.Trim().Length > 40 || string.IsNullOrWhiteSpace(data.IssuedBy) || data.IssuedBy.Length > 100 || data.PayerName is { Length: > 100 }
            || data.Lines is not { Count: > 0 and <= MaxLines } || data.Lines.Any(x => x is null || string.IsNullOrWhiteSpace(x.Description) || x.Description.Length > 200))
        {
            return Invalid;
        }

        var header = new List<PrintField>
        {
            new(PrintLabels.Get(l, "receipt.no"), data.ReceiptNo.Trim()),
            new(PrintLabels.Get(l, "receipt.date"), PrintFormat.LocalTime(data.IssuedAt, l)),
            new(PrintLabels.Get(l, "receipt.issuer"), data.IssuedBy.Trim()),
        };
        if (!string.IsNullOrWhiteSpace(data.PayerName))
        {
            header.Add(new PrintField(PrintLabels.Get(l, "receipt.payer"), data.PayerName.Trim()));
        }

        var rows = data.Lines.Select(x => (IReadOnlyList<string>)[x.Description.Trim(), PrintFormat.Money(x.Amount, l)]).ToList();
        foreach (var total in data.Lines.GroupBy(x => x.Amount.Currency).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            rows.Add([PrintLabels.Get(l, "receipt.total"), PrintFormat.Money(Money.Of(total.Sum(x => x.Amount.Amount), total.Key), l)]);
        }

        var table = new PrintTable(string.Empty, [PrintLabels.Get(l, "receipt.description"), PrintLabels.Get(l, "receipt.amount")], rows, [1]);
        return new PrintDocument(PrintLabels.Get(l, "receipt.title"), l, PrintPaper.Slip, header, [table],
            [PrintLabels.Get(l, "receipt.sign.payer") + ": ____________", PrintLabels.Get(l, "receipt.sign.issuer") + ": ____________"]);
    }
}
