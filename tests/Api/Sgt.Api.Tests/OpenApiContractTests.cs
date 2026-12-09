using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sgt.Api.Tests;

/// <summary>
/// Yayınlanan API sözleşmesi depodaki docs/api/openapi-v1.json ile aynı olmalıdır (ADR-0006).
/// Bilinçli değişiklikte SGT_UPDATE_OPENAPI=1 ile bir kez çalıştırıp dosyayı güncelleyin; kırıcıysa yeni sürüm açın.
/// </summary>
public sealed class OpenApiContractTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Published_contract_matches_committed_document()
    {
        var live = Normalize(await api.CreateClient().GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative)));
        var path = Path.Combine(RepositoryRoot(), "docs", "api", "openapi-v1.json");

        if (Environment.GetEnvironmentVariable("SGT_UPDATE_OPENAPI") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, live);
        }

        Assert.True(File.Exists(path), $"Sözleşme dosyası yok: {path}");
        Assert.True(live == Normalize(await File.ReadAllTextAsync(path)),
            "API sözleşmesi değişti: SGT_UPDATE_OPENAPI=1 ile docs/api/openapi-v1.json güncelleyin (kırıcıysa yeni sürüm).");
    }

    [Fact]
    public async Task Slot_and_assistant_sessions_are_separate_schemas()
    {
        var schemas = JsonNode.Parse(await api.CreateClient().GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative)))!["components"]!["schemas"]!.AsObject();

        Assert.True(schemas.ContainsKey("SlotSessionView"));
        Assert.True(schemas.ContainsKey("SessionView"));
        Assert.NotNull(schemas["SlotSessionView"]!["properties"]!["playerId"]);
        Assert.Null(schemas["SessionView"]!["properties"]!["playerId"]);
    }

    [Fact]
    public void Exposed_type_names_never_collide_in_schema_ids()
    {
        var clashes = Sgt.Api.OpenApiSchemaIds.AllExposedTypes()
            .GroupBy(x => x.Id)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(x => x.Type.FullName))}")
            .ToList();

        Assert.True(clashes.Count == 0, "Şema kimliği çakışması (tip adını değiştirin):\n" + string.Join("\n", clashes));
    }

    [Fact]
    public async Task Same_named_requests_of_two_modules_are_separate_schemas()
    {
        var schemas = JsonNode.Parse(await api.CreateClient().GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative)))!["components"]!["schemas"]!.AsObject();

        Assert.True(schemas.ContainsKey("SlotOpenIncidentRequest"));
        Assert.True(schemas.ContainsKey("AuditOpenIncidentRequest"));
        Assert.False(schemas.ContainsKey("OpenIncidentRequest"));
    }

    private static string Normalize(string json)
    {
        var node = JsonNode.Parse(json)!;
        node["servers"]?.AsArray().Clear();
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sgt.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Depo kökü bulunamadı.");
    }
}
