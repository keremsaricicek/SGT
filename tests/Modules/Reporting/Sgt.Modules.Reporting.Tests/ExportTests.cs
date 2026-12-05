using System.IO.Compression;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Export;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Application.Reports;
using Sgt.Modules.Reporting.Contracts;
using Sgt.Modules.Reporting.Domain;
using Sgt.Modules.Reporting.Infrastructure.Rendering;

namespace Sgt.Modules.Reporting.Tests;

public sealed class ExportTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static readonly IClock Clock = new ClockAt(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
    private static readonly UserId Me = new(Guid.NewGuid());
    private static readonly AuditContext Audit = new(Me, "PC-1", ReasonCode.Of("REPORT_EXPORT"), Guid.NewGuid());

    private static ReportTable Table(int rows = 2) => new(
        "cage", "Kasa raporu", Today.AddDays(-1), Today,
        [new ReportColumn("a", "Açıklama"), new ReportColumn("n", "Tutar", true)],
        Enumerable.Range(0, rows).Select(i => (IReadOnlyList<string>)[i == 0 ? "=HYPERLINK(\"x\")" : "Şişli İğne, çay; ğüöı", i == 0 ? "-5.00" : "12.50"]).ToList(), true);

    [Fact]
    public void KK4_csv_has_bom_semicolons_and_neutralises_formulas_in_text_only()
    {
        var file = new CsvReportRenderer().Render(Table(), DateTimeOffset.UtcNow);

        Assert.Equal([0xEF, 0xBB, 0xBF], file.Content[..3]);
        var text = Encoding.UTF8.GetString(file.Content, 3, file.Content.Length - 3);
        Assert.StartsWith("Açıklama;Tutar\r\n", text, StringComparison.Ordinal);
        Assert.Contains("'=HYPERLINK(\"\"x\"\")\";-5.00", text, StringComparison.Ordinal);
        Assert.Contains("\"Şişli İğne, çay; ğüöı\";12.50", text, StringComparison.Ordinal);
    }

    [Fact]
    public void KK4_xlsx_is_a_zip_with_brand_header_green_fill_and_numeric_cells()
    {
        var file = new XlsxReportRenderer().Render(Table(), new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));

        using var zip = new ZipArchive(new MemoryStream(file.Content));
        string Read(string name) => new StreamReader(zip.GetEntry(name)!.Open()).ReadToEnd();
        var sheet = Read("xl/worksheets/sheet1.xml");
        Assert.Contains("Sentez Gaming Technologies", sheet, StringComparison.Ordinal);
        Assert.Contains("<c r=\"B6\" s=\"3\"><v>-5.00</v></c>", sheet, StringComparison.Ordinal);
        Assert.Contains("29A28F", Read("xl/styles.xml"), StringComparison.Ordinal);
        Assert.Contains("=HYPERLINK", sheet, StringComparison.Ordinal); // metin olarak saklanır, formül değil
        Assert.DoesNotContain("<f>", sheet, StringComparison.Ordinal);
        System.Xml.Linq.XDocument.Parse(sheet);
    }

    [Fact]
    public void KK4_pdf_is_valid_structure_with_logo_page_numbers_and_turkish_glyphs()
    {
        var file = new PdfReportRenderer().Render(Table(rows: 200), DateTimeOffset.UtcNow);

        var text = Encoding.Latin1.GetString(file.Content);
        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.Contains("%%EOF", text, StringComparison.Ordinal);
        Assert.Contains("/DCTDecode", text, StringComparison.Ordinal);
        Assert.Contains("/Gbreve", text, StringComparison.Ordinal);
        Assert.Contains("0.161 0.635 0.561 rg", text, StringComparison.Ordinal); // #29A28F
        Assert.Contains("Sayfa 1 / 8", text, StringComparison.Ordinal);
        Assert.Contains("Sayfa 8 / 8", text, StringComparison.Ordinal);
        var startxref = long.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("xref", text[(int)startxref..], StringComparison.Ordinal);
    }

    [Fact]
    public void KK4_pdf_without_data_says_so()
    {
        var empty = Table() with { Rows = [], HasData = false };

        var text = Encoding.Latin1.GetString(new PdfReportRenderer().Render(empty, DateTimeOffset.UtcNow).Content);

        Assert.Contains("Veri yok", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KK1_KK2_KK5_request_is_idempotent_audited_and_validates_range_and_format()
    {
        var (repo, outbox, handler) = Setup();
        var id = Guid.NewGuid();
        var cmd = new RequestExportCommand(Tenant, id, "cage", Today.AddDays(-2), Today, ExportFormat.Csv, Audit);

        var first = await handler.Handle(cmd, default);
        var again = await handler.Handle(cmd, default);
        var clash = await handler.Handle(cmd with { Format = ExportFormat.Pdf }, default);

        Assert.Equal(id, first.Value);
        Assert.Equal(id, again.Value);
        Assert.Equal(ReportingErrors.DuplicateKeyMismatch, clash.Error);
        Assert.Single(repo.Jobs);
        var audit = Assert.IsType<ReportExportedV1>(Assert.Single(outbox.Events));
        Assert.Equal(("Requested", "cage", "Csv"), (audit.Kind, audit.ReportCode, audit.Format));
        Assert.Equal(Me, audit.Audit.Actor);

        Assert.Equal(ReportingErrors.InvalidRange, (await handler.Handle(cmd with { RequestId = Guid.NewGuid(), From = null }, default)).Error);
        Assert.Equal(ReportingErrors.InvalidFormat, (await handler.Handle(cmd with { RequestId = Guid.NewGuid(), Format = (ExportFormat)9 }, default)).Error);
        Assert.Equal(ReportingErrors.ReportNotFound, (await handler.Handle(cmd with { RequestId = Guid.NewGuid(), ReportCode = "x" }, default)).Error);
    }

    [Fact]
    public async Task KK2_KK3_KK6_process_completes_then_only_the_requester_downloads_with_audit()
    {
        var (repo, outbox, request) = Setup();
        var id = Guid.NewGuid();
        await request.Handle(new RequestExportCommand(Tenant, id, "cage", Today, Today, ExportFormat.Csv, Audit), default);
        repo.Claim(id);
        var catalog = new ReportCatalog([new CageReport(new CageByDay(_ => new Sgt.Modules.Finance.Contracts.DailyCageSummary(0, 0, 0, [])))]);
        var process = new ProcessExportHandler(new ReportRunner(catalog, Clock), catalog, Allow, [new CsvReportRenderer()], repo, new FakeUow(), Clock);
        var download = new DownloadExportHandler(repo, catalog, Allow, outbox, new FakeUow(), Clock);

        Assert.Equal(ReportingErrors.ExportNotReady, (await download.Handle(new DownloadExportCommand(Tenant, id, Audit), default)).Error);
        await process.Handle(new ProcessExportCommand(Tenant, id), default);

        var other = Audit with { Actor = new UserId(Guid.NewGuid()) };
        Assert.Equal(ReportingErrors.ExportNotFound, (await download.Handle(new DownloadExportCommand(Tenant, id, other), default)).Error);
        var file = (await download.Handle(new DownloadExportCommand(Tenant, id, Audit), default)).Value;
        Assert.Equal("cage_20261204_20261204.csv", file.FileName);
        Assert.Equal("text/csv; charset=utf-8", file.ContentType);
        Assert.Equal(["Requested", "Downloaded"], outbox.Events.Cast<ReportExportedV1>().Select(e => e.Kind));
    }

    [Fact]
    public async Task KK3_KK7_failures_are_written_to_the_job_and_do_not_throw()
    {
        var (repo, _, request) = Setup();
        var id = Guid.NewGuid();
        await request.Handle(new RequestExportCommand(Tenant, id, "cage", Today, Today, ExportFormat.Xlsx, Audit), default);
        repo.Claim(id);
        var catalog = new ReportCatalog([new CageReport(new CageByDay(_ => throw new InvalidOperationException("secret detail")))]);

        await new ProcessExportHandler(new ReportRunner(catalog, Clock), catalog, Allow, [new XlsxReportRenderer()], repo, new FakeUow(), Clock).Handle(new ProcessExportCommand(Tenant, id), default);

        Assert.Equal(ExportStatus.Failed, repo.Jobs[id].Status);
        Assert.DoesNotContain("secret", repo.Jobs[id].Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Job_state_only_moves_forward()
    {
        var job = ExportJob.Request(Guid.NewGuid(), Tenant, "cage", Today, Today, ExportFormat.Csv, Audit, DateTimeOffset.UtcNow);

        Assert.True(job.Complete("a.csv", "text/csv", [1], DateTimeOffset.UtcNow).IsFailure); // Pending'den tamamlanamaz
        Assert.True(job.Fail("x", DateTimeOffset.UtcNow).IsFailure);
    }

    private static readonly FakePermissions Allow = new(true);

    [Fact]
    public async Task Revoked_report_permission_blocks_status_download_and_rendering()
    {
        var (repo, outbox, request) = Setup();
        var id = Guid.NewGuid();
        await request.Handle(new RequestExportCommand(Tenant, id, "cage", Today, Today, ExportFormat.Csv, Audit), default);
        repo.Claim(id);
        var catalog = new ReportCatalog([new CageReport(new CageByDay(_ => new Sgt.Modules.Finance.Contracts.DailyCageSummary(0, 0, 0, [])))]);
        await new ProcessExportHandler(new ReportRunner(catalog, Clock), catalog, Allow, [new CsvReportRenderer()], repo, new FakeUow(), Clock).Handle(new ProcessExportCommand(Tenant, id), default);

        var revoked = new FakePermissions(false);
        Assert.Equal(ReportingErrors.ExportNotFound, (await new DownloadExportHandler(repo, catalog, revoked, outbox, new FakeUow(), Clock).Handle(new DownloadExportCommand(Tenant, id, Audit), default)).Error);
        Assert.Equal(ReportingErrors.ExportNotFound, (await new GetExportHandler(repo, catalog, revoked).Handle(new GetExportQuery(Tenant, Me, id), default)).Error);
        Assert.True((await new GetExportHandler(repo, catalog, Allow).Handle(new GetExportQuery(Tenant, Me, id), default)).IsSuccess);

        var id2 = Guid.NewGuid();
        await request.Handle(new RequestExportCommand(Tenant, id2, "cage", Today, Today, ExportFormat.Csv, Audit), default);
        repo.Claim(id2);
        await new ProcessExportHandler(new ReportRunner(catalog, Clock), catalog, revoked, [new CsvReportRenderer()], repo, new FakeUow(), Clock).Handle(new ProcessExportCommand(Tenant, id2), default);
        Assert.Equal(ExportStatus.Failed, repo.Jobs[id2].Status);
        Assert.Null(repo.Jobs[id2].Content);
    }

    private sealed class FakePermissions(bool allowed) : IPermissionChecker
    {
        public Task<bool> HasPermission(TenantId tenantId, UserId userId, string permission, CancellationToken ct) => Task.FromResult(allowed);
    }

    private static (FakeJobs Repo, FakeOutbox Outbox, RequestExportHandler Handler) Setup()
    {
        var repo = new FakeJobs();
        var outbox = new FakeOutbox();
        var catalog = new ReportCatalog([new CageReport(new CageByDay(_ => new Sgt.Modules.Finance.Contracts.DailyCageSummary(0, 0, 0, [])))]);
        return (repo, outbox, new RequestExportHandler(catalog, repo, outbox, new FakeUow(), Clock));
    }

    private sealed class FakeUow : IReportingUnitOfWork
    {
        public Task Commit(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeOutbox : IReportingOutbox
    {
        public List<IIntegrationEvent> Events { get; } = [];

        public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
    }

    private sealed class FakeJobs : IExportJobRepository
    {
        public Dictionary<Guid, ExportJob> Jobs { get; } = [];

        public void Add(ExportJob job) => Jobs[job.Id] = job;

        /// <summary>Depolama katmanının atomik Running geçişini taklit eder.</summary>
        public void Claim(Guid id)
        {
            var j = Jobs[id];
            Jobs[id] = ExportJob.Restore(j.Id, j.TenantId, j.ReportCode, j.From, j.To, j.Format, j.RequestAudit, j.RequestedAt, ExportStatus.Running, null, null, null, null, null);
        }

        public Task<ExportJob?> Get(TenantId tenantId, Guid jobId, CancellationToken ct) => Task.FromResult(Jobs.GetValueOrDefault(jobId));

        public Task<ExportJobView?> View(TenantId tenantId, Guid jobId, CancellationToken ct) => Task.FromResult<ExportJobView?>(null);

        public void SaveResult(ExportJob job) => Jobs[job.Id] = job;

        public Task<(TenantId TenantId, Guid JobId)?> ClaimNext(DateTimeOffset now, TimeSpan staleAfter, CancellationToken ct) => Task.FromResult<(TenantId, Guid)?>(null);

        public Task<int> PurgeContentBefore(DateTimeOffset cutoff, CancellationToken ct) => Task.FromResult(0);
    }
}
