using System.Text.RegularExpressions;
using Sgt.Modules.HumanResources.Application.Ports;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

/// <summary>
/// Özlük belge dosyalarını yerel diske yazan adaptör. Yalnızca şifreli bayt görür. Anahtar biçimi katıdır
/// (tenant/personel/belge, 32 hane hex); yol dışına çıkış mümkün değildir.
/// </summary>
internal sealed partial class FileSystemEmployeeDocumentStore(string root) : IEmployeeDocumentStore
{
    private readonly string _root = Path.GetFullPath(root);

    public async Task Save(string key, byte[] encryptedContent, CancellationToken ct)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        await File.WriteAllBytesAsync(temp, encryptedContent, ct);
        File.Move(temp, path, overwrite: true);
    }

    public async Task<byte[]?> Read(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }

    public Task Delete(string key, CancellationToken ct)
    {
        File.Delete(PathFor(key));
        return Task.CompletedTask;
    }

    private string PathFor(string key)
    {
        if (!KeyPattern().IsMatch(key))
        {
            throw new ArgumentException("Geçersiz depolama anahtarı.", nameof(key));
        }

        var path = Path.GetFullPath(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar)));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : throw new ArgumentException("Depolama anahtarı kök dizin dışına çıkıyor.", nameof(key));
    }

    [GeneratedRegex("^[0-9a-f]{32}/[0-9a-f]{32}/[0-9a-f]{32}$")]
    private static partial Regex KeyPattern();
}
