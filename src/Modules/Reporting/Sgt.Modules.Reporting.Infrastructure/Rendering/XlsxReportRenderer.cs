using System.IO.Compression;
using System.Security;
using System.Text;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Infrastructure.Rendering;

/// <summary>Excel (.xlsx), bağımlılıksız: kurumsal başlık, #29A28F başlık satırı, sayısal hücreler sayı olarak (Spec 047 KK4).</summary>
public sealed class XlsxReportRenderer : IReportRenderer
{
    private const int HeaderRow = 5;

    public ExportFormat Format => ExportFormat.Xlsx;

    public RenderedReport Render(ReportTable table, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(table);
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>
                """);
            Add(zip, "_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            Add(zip, "xl/workbook.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Escape(SheetName(table.Title))}" sheetId="1" r:id="rId1"/></sheets></workbook>
                """);
            Add(zip, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>
                """);
            Add(zip, "xl/styles.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font><font><b/><sz val="14"/><color rgb="FF{Brand.AccentHex}"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF{Brand.AccentHex}"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="4"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs></styleSheet>
                """);
            Add(zip, "xl/worksheets/sheet1.xml", Sheet(table, generatedAt));
        }

        return new RenderedReport("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx", memory.ToArray());
    }

    private static string Sheet(ReportTable t, DateTimeOffset generatedAt)
    {
        var sb = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.Append("<cols>");
        for (var c = 0; c < t.Columns.Count; c++)
        {
            var width = Math.Clamp(Math.Max(t.Columns[c].Title.Length, t.Rows.Take(200).Select(r => r[c].Length).DefaultIfEmpty(0).Max()) + 3, 12, 50);
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{width}\" customWidth=\"1\"/>");
        }

        sb.Append("</cols><sheetData>");
        Row(sb, 1, [Text("A1", Brand.Company, 2)]);
        Row(sb, 2, [Text("A2", t.Title, 2)]);
        Row(sb, 3, [Text("A3", $"{Brand.Period(t)}  |  {Brand.Generated(generatedAt)}", 0)]);
        Row(sb, HeaderRow, t.Columns.Select((c, i) => Text(Ref(i, HeaderRow), c.Title, 1)));
        for (var r = 0; r < t.Rows.Count; r++)
        {
            var rowNo = HeaderRow + 1 + r;
            Row(sb, rowNo, t.Rows[r].Select((v, i) => Value(Ref(i, rowNo), v, t.Columns[i].Numeric)));
        }

        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, int number, IEnumerable<string> cells) =>
        sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"<row r=\"{number}\">").AppendJoin(string.Empty, cells).Append("</row>");

    private static string Value(string cellRef, string value, bool numeric) =>
        numeric && decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _)
            ? $"<c r=\"{cellRef}\" s=\"3\"><v>{value}</v></c>"
            : value.Length == 0 ? string.Empty : Text(cellRef, value, 0);

    private static string Text(string cellRef, string value, int style) =>
        $"<c r=\"{cellRef}\" s=\"{style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(value)}</t></is></c>";

    private static string Ref(int column, int row)
    {
        var name = string.Empty;
        for (var c = column; c >= 0; c = (c / 26) - 1)
        {
            name = (char)('A' + (c % 26)) + name;
        }

        return name + row.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string SheetName(string title)
    {
        var clean = new string(title.Where(ch => ch is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\')).ToArray());
        return clean.Length is 0 ? "Rapor" : clean[..Math.Min(31, clean.Length)];
    }

    private static string Escape(string value) =>
        SecurityElement.Escape(new string(value.Where(ch => ch is '\t' or '\n' or '\r' || ch >= ' ').ToArray()))!;

    private static void Add(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(content.TrimStart()));
    }
}
