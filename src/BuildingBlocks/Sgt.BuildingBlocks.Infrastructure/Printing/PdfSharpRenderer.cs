using System.Reflection;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using Sgt.BuildingBlocks.Printing;

namespace Sgt.BuildingBlocks.Infrastructure.Printing;

/// <summary>Gömülü Liberation Sans (OFL) yazı tipini PDFsharp'a verir; sistem yazı tipine bağımlı değildir.</summary>
internal sealed class EmbeddedFontResolver : IFontResolver
{
    private const string Family = "LiberationSans";

    public static readonly EmbeddedFontResolver Instance = new();

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(isBold ? $"{Family}-Bold" : $"{Family}-Regular");

    public byte[]? GetFont(string faceName)
    {
        using var stream = typeof(EmbeddedFontResolver).Assembly.GetManifestResourceStream($"Sgt.BuildingBlocks.Infrastructure.Printing.Fonts.{faceName}.ttf")
            ?? throw new InvalidOperationException($"Gömülü yazı tipi bulunamadı: {faceName}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}

/// <summary>
/// <see cref="IPdfRenderer"/> PDFsharp (MIT) ile: başlık, alan listesi, tablolar, altbilgi. Slip = 80 mm genişlik (yükseklik içeriğe göre), A4 = sayfalı.
/// Uzun metin sütun genişliğine göre sarılır; tablo sayfaya sığmazsa yeni sayfaya geçer.
/// </summary>
public sealed class PdfSharpRenderer : IPdfRenderer
{
    public const int MaxTables = 20;
    public const int MaxRows = 5000;
    public const int MaxChars = 500_000;

    private static readonly object Gate = new();

    static PdfSharpRenderer()
    {
        lock (Gate)
        {
            GlobalFontSettings.UseWindowsFontsUnderWindows = false;
            GlobalFontSettings.FontResolver ??= EmbeddedFontResolver.Instance;
        }
    }

    public byte[] Render(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var rows = document.Tables.Sum(t => t.Rows.Count);
        var chars = document.Title.Length + document.Header.Sum(f => f.Label.Length + f.Value.Length) + document.Footer.Sum(f => f.Length)
            + document.Tables.Sum(t => t.Rows.Sum(r => r.Sum(c => c?.Length ?? 0)));
        if (document.Tables.Count > MaxTables || rows > MaxRows || chars > MaxChars)
        {
            throw new InvalidOperationException("Belge boyut sınırını aştı (en çok 20 tablo, 5000 satır, 500000 karakter).");
        }

        using var pdf = new PdfDocument();
        pdf.Info.Title = document.Title;
        pdf.Info.Creator = "SGT";
        var layout = new Layout(pdf, document.Paper);
        layout.Draw(document);
        using var output = new MemoryStream();
        pdf.Save(output);
        return output.ToArray();
    }

    private sealed class Layout
    {
        private const double Mm = 72.0 / 25.4;
        private readonly PdfDocument _pdf;
        private readonly bool _slip;
        private readonly double _width;
        private readonly double _margin;
        private readonly double _pageHeight;
        private readonly XFont _body;
        private readonly XFont _bold;
        private readonly XFont _title;
        private PdfPage _page = null!;
        private XGraphics _g = null!;
        private double _y;

        public Layout(PdfDocument pdf, PrintPaper paper)
        {
            _pdf = pdf;
            _slip = paper == PrintPaper.Slip;
            _width = _slip ? 80 * Mm : 210 * Mm;
            _pageHeight = _slip ? 400 * Mm : 297 * Mm; // fiş: tek uzun sayfa (taşarsa yeni sayfa)
            _margin = _slip ? 4 * Mm : 15 * Mm;
            var size = _slip ? 8 : 10;
            _body = new XFont("LiberationSans", size, XFontStyleEx.Regular);
            _bold = new XFont("LiberationSans", size, XFontStyleEx.Bold);
            _title = new XFont("LiberationSans", size + 4, XFontStyleEx.Bold);
            NewPage();
        }

        private double Line => _body.Height * 1.15;

        private double ContentWidth => _width - 2 * _margin;

        public void Draw(PrintDocument doc)
        {
            Text(doc.Title, _title, PrintAlign.Left, _margin, ContentWidth);
            _y += Line * 0.5;
            foreach (var f in doc.Header)
            {
                Field(f);
            }

            foreach (var t in doc.Tables)
            {
                _y += Line * 0.6;
                Table(t);
            }

            _y += Line;
            foreach (var line in doc.Footer)
            {
                Text(line, _body, PrintAlign.Left, _margin, ContentWidth);
                _y += Line * 0.8;
            }

            _g.Dispose();
        }

        private void NewPage()
        {
            _g?.Dispose();
            _page = _pdf.AddPage();
            _page.Width = XUnit.FromPoint(_width);
            _page.Height = XUnit.FromPoint(_pageHeight);
            _g = XGraphics.FromPdfPage(_page);
            _y = _margin;
        }

        private void Ensure(double height)
        {
            if (_y + height > _pageHeight - _margin)
            {
                NewPage();
            }
        }

        private void Field(PrintField f)
        {
            var labelWidth = ContentWidth * 0.38;
            var lines = Wrap(f.Value, _body, ContentWidth - labelWidth);
            Ensure(Line * lines.Count);
            _g.DrawString(f.Label, _bold, XBrushes.Black, new XRect(_margin, _y, labelWidth, Line), XStringFormats.TopLeft);
            foreach (var line in lines)
            {
                _g.DrawString(line, _body, XBrushes.Black, new XRect(_margin + labelWidth, _y, ContentWidth - labelWidth, Line), XStringFormats.TopLeft);
                _y += Line;
            }
        }

        private void Table(PrintTable t)
        {
            if (!string.IsNullOrEmpty(t.Title))
            {
                Ensure(Line * 2);
                Text(t.Title, _bold, PrintAlign.Left, _margin, ContentWidth);
            }

            var cols = Math.Max(1, t.Columns.Count);
            var widths = ColumnWidths(t, cols);
            Row(t.Columns, widths, t.RightAlignedColumns, _bold);
            _g.DrawLine(XPens.Black, _margin, _y, _width - _margin, _y);
            _y += 2;
            foreach (var row in t.Rows)
            {
                Row(row, widths, t.RightAlignedColumns, _body);
            }
        }

        private double[] ColumnWidths(PrintTable t, int cols)
        {
            // Sayısal (sağa yaslı) sütunlar içeriğine göre, kalan metin sütunlarına eşit pay.
            var widths = new double[cols];
            var fixedTotal = 0.0;
            var flexible = 0;
            for (var c = 0; c < cols; c++)
            {
                if (t.RightAlignedColumns.Contains(c))
                {
                    var max = t.Rows.Select(r => c < r.Count ? _g.MeasureString(r[c], _body).Width : 0).Append(_g.MeasureString(c < t.Columns.Count ? t.Columns[c] : string.Empty, _bold).Width).Max();
                    widths[c] = Math.Min(max + 6, ContentWidth * 0.5);
                    fixedTotal += widths[c];
                }
                else
                {
                    flexible++;
                }
            }

            var rest = Math.Max(ContentWidth - fixedTotal, ContentWidth * 0.2) / Math.Max(1, flexible);
            for (var c = 0; c < cols; c++)
            {
                if (widths[c] == 0)
                {
                    widths[c] = rest;
                }
            }

            return widths;
        }

        private void Row(IReadOnlyList<string> cells, double[] widths, IReadOnlyList<int> right, XFont font)
        {
            var wrapped = widths.Select((w, c) => Wrap(c < cells.Count ? cells[c] : string.Empty, font, w - 3)).ToList();
            var height = Line * wrapped.Max(w => w.Count);
            Ensure(height);
            var x = _margin;
            for (var c = 0; c < widths.Length; c++)
            {
                var yy = _y;
                foreach (var line in wrapped[c])
                {
                    var format = right.Contains(c) ? XStringFormats.TopRight : XStringFormats.TopLeft;
                    _g.DrawString(line, font, XBrushes.Black, new XRect(x, yy, widths[c] - 3, Line), format);
                    yy += Line;
                }

                x += widths[c];
            }

            _y += height;
        }

        private void Text(string text, XFont font, PrintAlign align, double x, double width)
        {
            foreach (var line in Wrap(text, font, width))
            {
                Ensure(Line);
                _g.DrawString(line, font, XBrushes.Black, new XRect(x, _y, width, Line), align == PrintAlign.Right ? XStringFormats.TopRight : XStringFormats.TopLeft);
                _y += font.Height * 1.15;
            }
        }

        private List<string> Wrap(string text, XFont font, double width)
        {
            var lines = new List<string>();
            foreach (var paragraph in (text ?? string.Empty).Split('\n'))
            {
                var current = string.Empty;
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var candidate = current.Length == 0 ? word : current + " " + word;
                    if (_g.MeasureString(candidate, font).Width <= width || current.Length == 0)
                    {
                        current = candidate;
                    }
                    else
                    {
                        lines.Add(current);
                        current = word;
                    }
                }

                lines.Add(current);
            }

            return lines;
        }
    }
}
