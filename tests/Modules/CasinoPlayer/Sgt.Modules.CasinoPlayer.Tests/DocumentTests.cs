using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Documents;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Tests;

/// <summary>Spec 021: oyuncu belge yükleme.</summary>
public sealed class DocumentTests
{
    private static readonly byte[] Pdf = [.. "%PDF-1.7 deneme"u8];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private readonly FakePlayers _players = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new();
    private readonly FakeProtector _protector = new();
    private readonly FakeDocumentStore _store = new();

    [Fact]
    public async Task KK1_KK3_upload_encrypts_content_and_keeps_hash()
    {
        var id = await Register("D1");

        var result = await Upload(id, "kimlik.pdf", "application/pdf", Pdf);

        Assert.True(result.IsSuccess);
        var stored = Assert.Single(_store.Files).Value;
        Assert.DoesNotContain("%PDF", System.Text.Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        var document = Assert.Single((await _players.Get(PlayerTests.Tenant, id, default))!.Documents);
        Assert.Equal(64, document.Sha256.Length);
        Assert.Equal(Pdf.Length, document.SizeBytes);
    }

    [Fact]
    public async Task KK1_empty_oversized_wrong_type_and_mismatching_content_are_rejected()
    {
        var id = await Register("D2");

        Assert.Equal(PlayerErrors.FileEmpty, (await Upload(id, "a.pdf", "application/pdf", [])).Error);
        Assert.Equal(PlayerErrors.FileTooLarge, (await Upload(id, "a.pdf", "application/pdf", new byte[PlayerDocument.MaxBytes + 1])).Error);
        Assert.Equal(PlayerErrors.FileTypeNotAllowed, (await Upload(id, "a.exe", "application/x-msdownload", Pdf)).Error);
        Assert.Equal(PlayerErrors.FileContentMismatch, (await Upload(id, "a.pdf", "application/pdf", Jpeg)).Error);
        Assert.Equal(PlayerErrors.FileContentMismatch, (await Upload(id, "a.png", "image/png", Pdf)).Error);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task KK2_file_name_is_stripped_of_path_and_limit_is_20_active()
    {
        var id = await Register("D3");

        await Upload(id, @"C:\Users\x\..\kimlik.pdf", "application/pdf", Pdf);
        Assert.Equal("kimlik.pdf", (await _players.Get(PlayerTests.Tenant, id, default))!.Documents.Single().FileName);
        Assert.Equal(PlayerErrors.FileNameInvalid, (await Upload(id, "  ", "application/pdf", Pdf)).Error);

        for (var i = 1; i < Player.MaxActiveDocuments; i++)
        {
            Assert.True((await Upload(id, $"d{i}.pdf", "application/pdf", Pdf)).IsSuccess);
        }

        Assert.Equal(PlayerErrors.DocumentLimitReached, (await Upload(id, "fazla.pdf", "application/pdf", Pdf)).Error);
    }

    [Fact]
    public async Task KK6_download_returns_original_content_and_records_view()
    {
        var id = await Register("D4");
        var documentId = (await Upload(id, "k.jpg", "image/jpeg", Jpeg)).Value;
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        var file = await Download(id, documentId);

        Assert.Equal(Jpeg, file.Value.Content);
        Assert.Equal("image/jpeg", file.Value.ContentType);
        Assert.Equal(PlayerChangeKind.DocumentViewed, Assert.Single(player.PendingChanges).Kind);
        Assert.Equal("Identity", player.PendingChanges[0].Detail);
    }

    [Fact]
    public async Task KK3_tampered_or_missing_file_is_reported()
    {
        var id = await Register("D5");
        var documentId = (await Upload(id, "k.pdf", "application/pdf", Pdf)).Value;
        var key = _store.Files.Keys.Single();

        _store.Files[key] = System.Text.Encoding.UTF8.GetBytes(_protector.Protect(Convert.ToBase64String("%PDF-baska"u8)));
        Assert.Equal(PlayerErrors.DocumentCorrupt, (await Download(id, documentId)).Error);

        _store.Files.Clear();
        Assert.Equal(PlayerErrors.DocumentFileMissing, (await Download(id, documentId)).Error);
    }

    [Fact]
    public async Task KK5_KK7_list_hides_archived_and_archived_cannot_be_downloaded()
    {
        var id = await Register("D6");
        var first = (await Upload(id, "a.pdf", "application/pdf", Pdf)).Value;
        await Upload(id, "b.pdf", "application/pdf", Pdf);

        var archive = await new ArchivePlayerDocumentHandler(_players, _unitOfWork, _clock).Handle(
            new ArchivePlayerDocumentCommand(PlayerTests.Tenant, id, first, PlayerTests.Audit()), default);
        var list = await new ListPlayerDocumentsHandler(_players).Handle(new ListPlayerDocumentsQuery(PlayerTests.Tenant, id), default);

        Assert.True(archive.IsSuccess);
        Assert.Equal("b.pdf", Assert.Single(list.Value).FileName);
        Assert.Equal(PlayerErrors.DocumentNotFound, (await Download(id, first)).Error);
        Assert.Equal(2, _store.Files.Count); // arşivlenen belgenin dosyası SAKLANIR (imha ayrı süreç)
        Assert.Equal(PlayerErrors.DocumentNotFound, (await new ArchivePlayerDocumentHandler(_players, _unitOfWork, _clock).Handle(
            new ArchivePlayerDocumentCommand(PlayerTests.Tenant, id, first, PlayerTests.Audit()), default)).Error);
    }

    [Fact]
    public async Task Failed_commit_removes_file_only_when_row_surely_absent()
    {
        var id = await Register("D8");
        _unitOfWork.Fail = true;
        _players.DocumentRowsPersisted = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Upload(id, "k.pdf", "application/pdf", Pdf));

        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task Failed_commit_keeps_file_when_row_exists_or_state_is_unknown()
    {
        var id = await Register("D8b");
        _unitOfWork.Fail = true;
        _players.DocumentRowsPersisted = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Upload(id, "a.pdf", "application/pdf", Pdf));
        Assert.Single(_store.Files);

        _store.Files.Clear();
        _players.DocumentRowLookupFails = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Upload(id, "b.pdf", "application/pdf", Pdf));
        Assert.Single(_store.Files);
    }

    [Fact]
    public void Document_root_is_required_outside_development()
    {
        Assert.Throws<InvalidOperationException>(() => DocumentRootPolicy.Resolve(null, isDevelopment: false));
        Assert.Throws<InvalidOperationException>(() => DocumentRootPolicy.Resolve("  ", isDevelopment: false));
        Assert.Equal("/var/sgt/docs", DocumentRootPolicy.Resolve("/var/sgt/docs", isDevelopment: false));
        Assert.StartsWith(Path.GetTempPath(), DocumentRootPolicy.Resolve(null, isDevelopment: true), StringComparison.Ordinal);
    }

    [Fact]
    public async Task KK8_audit_detail_has_no_file_name()
    {
        var id = await Register("D7");
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        await Upload(id, "ahmet-yilmaz-pasaport.pdf", "application/pdf", Pdf);

        var change = Assert.Single(player.PendingChanges);
        Assert.Equal(PlayerChangeKind.DocumentUploaded, change.Kind);
        Assert.DoesNotContain("ahmet", change.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unknown_player_is_not_found()
    {
        Assert.Equal(PlayerErrors.PlayerNotFound, (await Upload(PlayerId.New(), "a.pdf", "application/pdf", Pdf)).Error);
    }

    private Task<Result<Guid>> Upload(PlayerId id, string name, string contentType, byte[] content) =>
        new UploadPlayerDocumentHandler(_players, _unitOfWork, _store, _protector, _clock).Handle(
            new UploadPlayerDocumentCommand(PlayerTests.Tenant, id, PlayerDocumentKind.Identity, name, contentType, content, PlayerTests.Audit()), default);

    private Task<Result<PlayerDocumentFile>> Download(PlayerId id, Guid documentId) =>
        new DownloadPlayerDocumentHandler(_players, _unitOfWork, _store, _protector, _clock).Handle(
            new DownloadPlayerDocumentCommand(PlayerTests.Tenant, id, documentId, PlayerTests.Audit()), default);

    private async Task<PlayerId> Register(string document) =>
        new((await new RegisterPlayerHandler(_players, _unitOfWork, _clock).Handle(
            new RegisterPlayerCommand(PlayerTests.Tenant, PlayerTests.Details(document: document), PlayerTests.Audit()), default)).Value.PlayerId);
}
