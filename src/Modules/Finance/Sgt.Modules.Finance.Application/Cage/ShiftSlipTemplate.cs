using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Printing;

namespace Sgt.Modules.Finance.Application.Cage;

/// <summary>
/// Kasa vardiya fişi şablonu (Spec 070): vardiya özetinden 80 mm fiş. Kasiyer adı yerine kimlik kısaltması basılır (kişisel veri yok);
/// kapanış sayımı varsa beklenen/sayılan/fark, yoksa beklenen bakiyeler. İmza satırları vardır.
/// </summary>
public static class ShiftSlipTemplate
{
    public static PrintDocument Build(ShiftSummary shift, string? locale)
    {
        ArgumentNullException.ThrowIfNull(shift);
        var l = PrintLocale.Normalize(locale);
        var header = new List<PrintField>
        {
            new(PrintLabels.Get(l, "slip.shift"), shift.ShiftId.ToString("N")[..8].ToUpperInvariant()),
            new(PrintLabels.Get(l, "slip.cashier"), shift.CashierId.ToString("N")[..8].ToUpperInvariant()),
            new(PrintLabels.Get(l, "slip.terminal"), shift.Terminal),
            new(PrintLabels.Get(l, "slip.opened"), PrintFormat.LocalTime(shift.OpenedAt, l)),
            new(PrintLabels.Get(l, "slip.closed"), shift.ClosedAt is { } closed ? PrintFormat.LocalTime(closed, l) : PrintLabels.Get(l, "slip.open")),
            new(PrintLabels.Get(l, "slip.transactions"), shift.Transactions.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        };
        if (!string.IsNullOrWhiteSpace(shift.ClosingNote))
        {
            header.Add(new PrintField(PrintLabels.Get(l, "slip.note"), shift.ClosingNote!));
        }

        var tables = new List<PrintTable>();
        if (shift.ClosingCounts.Count > 0)
        {
            tables.Add(new PrintTable(
                PrintLabels.Get(l, "slip.counts"),
                [PrintLabels.Get(l, "slip.instrument"), PrintLabels.Get(l, "slip.expected"), PrintLabels.Get(l, "slip.counted"), PrintLabels.Get(l, "slip.variance")],
                shift.ClosingCounts.OrderBy(c => c.Currency, StringComparer.Ordinal).ThenBy(c => c.Instrument, StringComparer.Ordinal)
                    .Select(c => (IReadOnlyList<string>)[$"{c.Instrument} {c.Currency}", PrintFormat.Amount(c.Expected, l), PrintFormat.Amount(c.Counted, l), PrintFormat.Amount(c.Variance, l)]).ToList(),
                [1, 2, 3]));
        }
        else
        {
            tables.Add(new PrintTable(
                PrintLabels.Get(l, "slip.balances"),
                [PrintLabels.Get(l, "slip.instrument"), PrintLabels.Get(l, "slip.expected")],
                shift.Balances.OrderBy(b => b.Currency, StringComparer.Ordinal).ThenBy(b => b.Instrument, StringComparer.Ordinal)
                    .Select(b => (IReadOnlyList<string>)[$"{b.Instrument} {b.Currency}", PrintFormat.Amount(b.Expected, l)]).ToList(),
                [1]));
        }

        return new PrintDocument(
            PrintLabels.Get(l, "slip.title"), l, PrintPaper.Slip, header, tables,
            [PrintLabels.Get(l, "slip.sign.cashier") + ": ____________", PrintLabels.Get(l, "slip.sign.supervisor") + ": ____________"]);
    }
}
