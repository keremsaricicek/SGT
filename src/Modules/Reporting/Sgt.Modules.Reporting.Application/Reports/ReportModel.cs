using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Reports;

public sealed record ReportColumn(string Key, string Title, bool Numeric = false);

/// <summary>Raporun ortak tablo çıktısı (Spec 045 KK1): ekran, CSV, Excel ve PDF aynı veriyi kullanır. HasData=false: kaynak bağlı değil.</summary>
public sealed record ReportTable(string Code, string Title, DateOnly From, DateOnly To, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, bool HasData);

/// <summary>Bir raporun üreteceği ham satırlar; null satır listesi "kaynak yok" demektir.</summary>
public sealed record ReportData(IReadOnlyList<IReadOnlyList<string>>? Rows)
{
    public static ReportData NoData { get; } = new((IReadOnlyList<IReadOnlyList<string>>?)null);
}

/// <summary>Zorunlu tarih aralığı (Spec 045 KK2): en çok 93 gün, bitiş bugünden ileri olamaz.</summary>
public sealed record ReportRange
{
    public const int MaxDays = 93;

    private ReportRange(DateOnly from, DateOnly to)
    {
        From = from;
        To = to;
    }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public static Result<ReportRange> Create(DateOnly? from, DateOnly? to, DateOnly today)
    {
        if (from is not { } f || to is not { } t || f > t || t > today || t.DayNumber - f.DayNumber >= MaxDays)
        {
            return ReportingErrors.InvalidRange;
        }

        return new ReportRange(f, t);
    }

    /// <summary>Aralığın UTC başlangıcı (ilk iş gününün başı).</summary>
    public DateTimeOffset FromInstant => BusinessDay.For(From).Start;

    /// <summary>Aralığın UTC bitişi (hariç; son iş gününün sonu).</summary>
    public DateTimeOffset ToInstant => BusinessDay.For(To).End;

    public IEnumerable<BusinessDay> Days()
    {
        for (var d = From; d <= To; d = d.AddDays(1))
        {
            yield return BusinessDay.For(d);
        }
    }
}

/// <summary>Bir rapor stratejisi: yeni rapor = yeni sınıf (K1). Yetki kodu rapor başınadır.</summary>
public interface IReportDefinition
{
    string Code { get; }

    string Permission { get; }

    string Title { get; }

    IReadOnlyList<ReportColumn> Columns { get; }

    Task<ReportData> Build(TenantId tenantId, ReportRange range, CancellationToken ct);
}

public static class ReportFormat
{
    public static string Num(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    public static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>a/b yüzde olarak; b sıfırsa boş.</summary>
    public static string Percent(decimal a, decimal b) => b == 0 ? string.Empty : Num(a / b * 100m);
}

public sealed class ReportCatalog(IEnumerable<IReportDefinition> definitions)
{
    private readonly Dictionary<string, IReportDefinition> _byCode = definitions.ToDictionary(d => d.Code, StringComparer.Ordinal);

    public IReadOnlyCollection<IReportDefinition> All => _byCode.Values;

    public IReportDefinition? Find(string code) => code is not null && _byCode.TryGetValue(code, out var d) ? d : null;
}

/// <summary>Raporu kurar (ekran ve dışa aktarım ortak kullanır); yetki çağıran katmanda denetlenir.</summary>
public sealed class ReportRunner(ReportCatalog catalog, IClock clock)
{
    public async Task<Result<ReportTable>> Build(TenantId tenantId, string code, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var definition = catalog.Find(code);
        if (definition is null)
        {
            return ReportingErrors.ReportNotFound;
        }

        var range = ReportRange.Create(from, to, clock.LocalToday());
        if (range.IsFailure)
        {
            return range.Error;
        }

        var data = await definition.Build(tenantId, range.Value, ct);
        return new ReportTable(definition.Code, definition.Title, range.Value.From, range.Value.To, definition.Columns, data.Rows ?? [], data.Rows is not null);
    }
}

public sealed record RunReportQuery(TenantId TenantId, string Code, DateOnly? From, DateOnly? To, int Page, int PageSize);

public sealed record ReportPage(
    string Code, string Title, DateOnly From, DateOnly To, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows,
    int Page, int PageSize, int TotalRows, bool HasData);

public sealed class RunReportHandler(ReportRunner runner) : IQueryHandler<RunReportQuery, Result<ReportPage>>
{
    public const int MaxPageSize = 500;

    public async Task<Result<ReportPage>> Handle(RunReportQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Page < 1 || query.PageSize is < 1 or > MaxPageSize)
        {
            return ReportingErrors.InvalidPage;
        }

        var table = await runner.Build(query.TenantId, query.Code, query.From, query.To, ct);
        if (table.IsFailure)
        {
            return table.Error;
        }

        var t = table.Value;
        var rows = t.Rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return new ReportPage(t.Code, t.Title, t.From, t.To, t.Columns, rows, query.Page, query.PageSize, t.Rows.Count, t.HasData);
    }
}
