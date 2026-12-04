using System.Globalization;
using System.Text;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Infrastructure.Rendering;

/// <summary>
/// PDF, bağımlılıksız (Helvetica + gömülü JPEG logo): A4 yatay, kurumsal başlık, #29A28F tablo başlığı, sayfa numarası (Spec 047 KK4).
/// Türkçe harfler /Differences ile Helvetica'nın Gbreve/Scedilla/Idotaccent/dotlessi glifleriyle yazılır.
/// </summary>
public sealed class PdfReportRenderer : IReportRenderer
{
    private const double PageW = 842;
    private const double PageH = 595;
    private const double Margin = 36;
    private const double RowH = 15;
    private const double TableTop = PageH - 134;
    private const double TableBottom = 44;
    private const double FontSize = 8;

    // Windows-1252'de kullanılmayan kodlara eşlenen Türkçe harfler.
    private static readonly Dictionary<char, (byte Code, string Glyph)> Turkish = new()
    {
        ['Ğ'] = (0x91, "Gbreve"), ['ğ'] = (0x92, "gbreve"), ['Ş'] = (0x93, "Scedilla"),
        ['ş'] = (0x94, "scedilla"), ['İ'] = (0x95, "Idotaccent"), ['ı'] = (0x96, "dotlessi"),
    };

    public ExportFormat Format => ExportFormat.Pdf;

    public RenderedReport Render(ReportTable table, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(table);
        var perPage = (int)((TableTop - TableBottom) / RowH) - 1;
        var chunks = table.Rows.Count == 0 ? [Array.Empty<IReadOnlyList<string>>()] : table.Rows.Chunk(perPage).ToList();
        var widths = ColumnWidths(table);
        var logo = Brand.LogoJpeg;
        var (lw, lh, lc) = Brand.JpegInfo(logo);

        // Nesne numaraları: 1 katalog, 2 sayfalar, 3 font, 4 kalın font, 5 kodlama, 6 logo, sonra sayfa/içerik çiftleri.
        var objects = new List<byte[]>();
        var kids = new StringBuilder();
        for (var p = 0; p < chunks.Count; p++)
        {
            kids.Append(CultureInfo.InvariantCulture, $"{7 + (p * 2)} 0 R ");
        }

        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Ascii($"<< /Type /Pages /Kids [{kids}] /Count {chunks.Count} >>"));
        objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding 5 0 R >>"));
        objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding 5 0 R >>"));
        objects.Add(Ascii($"<< /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [{string.Join(' ', Turkish.Values.OrderBy(v => v.Code).Select(v => $"{v.Code} /{v.Glyph}"))}] >>"));
        objects.Add(Concat(
            Ascii($"<< /Type /XObject /Subtype /Image /Width {lw} /Height {lh} /ColorSpace {(lc == 1 ? "/DeviceGray" : "/DeviceRGB")} /BitsPerComponent 8 /Filter /DCTDecode /Length {logo.Length} >>\nstream\n"),
            logo,
            Ascii("\nendstream")));

        for (var p = 0; p < chunks.Count; p++)
        {
            var content = Encoding.Latin1.GetBytes(PageContent(table, chunks[p], widths, p + 1, chunks.Count, generatedAt));
            objects.Add(Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageW} {PageH}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> /XObject << /Logo 6 0 R >> >> /Contents {8 + (p * 2)} 0 R >>"));
            objects.Add(Concat(Ascii($"<< /Length {content.Length} >>\nstream\n"), content, Ascii("\nendstream")));
        }

        return new RenderedReport("application/pdf", "pdf", Assemble(objects));
    }

    private static string PageContent(ReportTable t, IReadOnlyList<string>[] rows, double[] widths, int page, int pages, DateTimeOffset generatedAt)
    {
        var s = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;

        // Başlık: logo + şirket adı, marka yeşili çizgi.
        s.Append(inv, $"q 46 0 0 46 {Margin} {PageH - 36 - 46} cm /Logo Do Q\n");
        Text(s, "F2", 16, Margin + 56, PageH - 62, Brand.Company, 0.1, 0.1, 0.1);
        Text(s, "F1", 9, Margin + 56, PageH - 76, "S Plus  |  Gizli: yalnız yetkili kullanım için", 0.35, 0.35, 0.35);
        s.Append(inv, $"{Brand.AccentR:0.###} {Brand.AccentG:0.###} {Brand.AccentB:0.###} rg {Margin} {PageH - 90} {PageW - (2 * Margin)} 3 re f\n");
        Text(s, "F2", 13, Margin, PageH - 108, t.Title, 0.1, 0.1, 0.1);
        Text(s, "F1", 9, PageW - Margin - 220, PageH - 108, $"{Brand.Period(t)}   {Brand.Generated(generatedAt)}", 0.35, 0.35, 0.35);

        // Tablo başlığı.
        var y = TableTop;
        s.Append(inv, $"{Brand.AccentR:0.###} {Brand.AccentG:0.###} {Brand.AccentB:0.###} rg {Margin} {y - 4} {PageW - (2 * Margin)} {RowH} re f\n");
        var x = Margin;
        for (var c = 0; c < t.Columns.Count; c++)
        {
            Cell(s, "F2", x, y, widths[c], t.Columns[c].Title, t.Columns[c].Numeric, 1, 1, 1);
            x += widths[c];
        }

        if (!t.HasData && rows.Length == 0)
        {
            Text(s, "F1", 10, Margin + 4, y - RowH - 8, "Veri yok (bu rapor için kaynak bağlı değil).", 0.3, 0.3, 0.3);
        }
        else if (rows.Length == 0)
        {
            Text(s, "F1", 10, Margin + 4, y - RowH - 8, "Seçilen aralıkta kayıt yok.", 0.3, 0.3, 0.3);
        }

        for (var r = 0; r < rows.Length; r++)
        {
            y -= RowH;
            if (r % 2 == 1)
            {
                s.Append(inv, $"0.945 0.973 0.969 rg {Margin} {y - 4} {PageW - (2 * Margin)} {RowH} re f\n");
            }

            x = Margin;
            for (var c = 0; c < t.Columns.Count; c++)
            {
                Cell(s, "F1", x, y, widths[c], rows[r][c], t.Columns[c].Numeric, 0.1, 0.1, 0.1);
                x += widths[c];
            }
        }

        Text(s, "F1", 8, Margin, 22, $"{Brand.Company}  -  {t.Code}", 0.45, 0.45, 0.45);
        Text(s, "F1", 8, PageW - Margin - 60, 22, $"Sayfa {page} / {pages}", 0.45, 0.45, 0.45);
        return s.ToString();
    }

    private static void Cell(StringBuilder s, string font, double x, double y, double width, string value, bool right, double r, double g, double b)
    {
        var maxChars = Math.Max(1, (int)((width - 6) / (FontSize * 0.52)));
        var text = value.Length > maxChars ? value[..Math.Max(1, maxChars - 2)] + ".." : value;
        var textWidth = text.Length * FontSize * 0.52;
        Text(s, font, FontSize, right ? x + width - 3 - textWidth : x + 3, y, text, r, g, b);
    }

    private static void Text(StringBuilder s, string font, double size, double x, double y, string value, double r, double g, double b) =>
        s.Append(CultureInfo.InvariantCulture, $"BT {r:0.###} {g:0.###} {b:0.###} rg /{font} {size} Tf {x:0.##} {y:0.##} Td ({Escape(value)}) Tj ET\n");

    /// <summary>Latin1 dizgisi: kaçışlı metin; Türkçe harfler özel kodlarla, desteklenmeyenler '?'.</summary>
    internal static string Escape(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            var c = Turkish.TryGetValue(ch, out var t) ? (char)t.Code
                : ch == '€' ? (char)0x80
                : ch is >= ' ' and < (char)0x7F or >= (char)0xA0 and <= (char)0xFF ? ch
                : '?';
            if (c is '\\' or '(' or ')')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static double[] ColumnWidths(ReportTable t)
    {
        var weights = t.Columns.Select((c, i) => (double)Math.Clamp(
            Math.Max(c.Title.Length, t.Rows.Take(300).Select(r => r[i].Length).DefaultIfEmpty(0).Max()), 6, 28)).ToArray();
        var total = weights.Sum();
        return weights.Select(w => w / total * (PageW - (2 * Margin))).ToArray();
    }

    private static byte[] Assemble(List<byte[]> objects)
    {
        using var ms = new MemoryStream();
        void Write(byte[] b) => ms.Write(b);
        Write(Ascii("%PDF-1.4\n"));
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Position);
            Write(Ascii($"{i + 1} 0 obj\n"));
            Write(objects[i]);
            Write(Ascii("\nendobj\n"));
        }

        var xref = ms.Position;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(Ascii(sb.ToString()));
        return ms.ToArray();
    }

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    private static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(p => p)];
}
