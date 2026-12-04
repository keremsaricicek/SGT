using System.Text;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Infrastructure.Rendering;

/// <summary>CSV: UTF-8 BOM (Excel Türkçe karakter), ';' ayraç; metin hücreleri formül enjeksiyonuna karşı korunur (Spec 047 KK4).</summary>
public sealed class CsvReportRenderer : IReportRenderer
{
    public ExportFormat Format => ExportFormat.Csv;

    public RenderedReport Render(ReportTable table, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(table);
        var sb = new StringBuilder();
        sb.Append(string.Join(';', table.Columns.Select(c => Cell(c.Title, numeric: false)))).Append("\r\n");
        foreach (var row in table.Rows)
        {
            sb.Append(string.Join(';', row.Select((v, i) => Cell(v, table.Columns[i].Numeric)))).Append("\r\n");
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        return new RenderedReport("text/csv; charset=utf-8", "csv", [.. preamble, .. body]);
    }

    internal static string Cell(string value, bool numeric)
    {
        if (!numeric && value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }
}
