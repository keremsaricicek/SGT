using System.Reflection;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;

namespace Sgt.Api;

/// <summary>
/// OpenAPI şema kimliği: iki modülde aynı adlı tip varsa ikisi de modül önekiyle yayınlanır
/// (ör. SlotOpenIncidentRequest, AuditOpenIncidentRequest). Aksi halde şemalar sessizce birleşirdi.
/// Çakışma kümesi derlemelerden hesaplanır; sıradan bağımsızdır.
/// </summary>
public static class OpenApiSchemaIds
{
    private static readonly Lazy<Dictionary<string, int>> NameCounts = new(Scan);

    public static void Configure(OpenApiOptions options) =>
        options.CreateSchemaReferenceId = info => SchemaId(info);

    public static string? SchemaId(JsonTypeInfo info)
    {
        var id = OpenApiOptions.CreateDefaultSchemaReferenceId(info);
        return id is null ? null : Resolve(info.Type, id);
    }

    /// <summary>Tipin yayınlanacak şema adı (jenerik olmayan, çakışan adlara modül öneki eklenir).</summary>
    public static string Resolve(Type type, string defaultId) =>
        !type.IsGenericType && NameCounts.Value.TryGetValue(type.Name, out var n) && n > 1 && ModuleOf(type) is { } m
            ? m + defaultId
            : defaultId;

    /// <summary>Tüm kimlikler benzersiz mi denetlemek için (test): modül tiplerinin yayınlanacak adları.</summary>
    public static IEnumerable<(Type Type, string Id)> AllExposedTypes() =>
        ModuleTypes().Where(t => !t.IsGenericType && t.Name != "AssemblyMarker").Select(t => (t, Resolve(t, t.Name)));

    private static string? ModuleOf(Type type)
    {
        var parts = (type.Namespace ?? string.Empty).Split('.');
        return parts is ["Sgt", "Modules", _, ..] ? parts[2] : null;
    }

    private static Dictionary<string, int> Scan() =>
        ModuleTypes().GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.Count());

    private static IEnumerable<Type> ModuleTypes()
    {
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "Sgt.Modules.*.dll"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.EndsWith(".Infrastructure", StringComparison.Ordinal) || name.EndsWith(".Tests", StringComparison.Ordinal))
            {
                continue; // şema satırları/migration anlık görüntüleri API'ye çıkmaz
            }

            Type[] types;
            try
            {
                types = Assembly.Load(new AssemblyName(name)).GetExportedTypes();
            }
            catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or ReflectionTypeLoadException or BadImageFormatException)
            {
                continue;
            }

            foreach (var t in types.Where(t => !t.IsNested))
            {
                yield return t;
            }
        }
    }
}
