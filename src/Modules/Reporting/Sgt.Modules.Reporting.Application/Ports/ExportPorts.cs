using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Ports;

public sealed record RenderedReport(string ContentType, string Extension, byte[] Content);

/// <summary>Bir dışa aktarım biçimi (CSV, Excel, PDF); yeni biçim yeni adaptör demektir (K1).</summary>
public interface IReportRenderer
{
    ExportFormat Format { get; }

    RenderedReport Render(ReportTable table, DateTimeOffset generatedAt);
}

public sealed record ExportJobView(
    Guid Id, string ReportCode, DateOnly From, DateOnly To, string Format, string Status, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt, string? Error, bool HasFile);

public interface IExportJobRepository
{
    void Add(ExportJob job);

    /// <summary>İçerik dahil tam kayıt (işleme ve indirme).</summary>
    Task<ExportJob?> Get(TenantId tenantId, Guid jobId, CancellationToken ct);

    /// <summary>İçeriksiz görünüm (durum sorgusu).</summary>
    Task<ExportJobView?> View(TenantId tenantId, Guid jobId, CancellationToken ct);

    void SaveResult(ExportJob job);

    /// <summary>Bekleyen (veya süresi dolmuş Running) bir işi atomik olarak Running yapar; yoksa null. Sistem işçisi içindir (tenant'lar arası).</summary>
    Task<(TenantId TenantId, Guid JobId)?> ClaimNext(DateTimeOffset now, TimeSpan staleAfter, CancellationToken ct);

    /// <summary>Saklama süresi dolan dosya içeriklerini siler; silinen iş sayısını verir.</summary>
    Task<int> PurgeContentBefore(DateTimeOffset cutoff, CancellationToken ct);
}
