namespace Sgt.Modules.CasinoPlayer.Application.Ports;

/// <summary>
/// Belge dosyası deposu (Spec 021 KK4). Yalnızca şifrelenmiş bayt alır; dosya sistemi, nesne deposu vb. adaptörler
/// Infrastructure'dadır. Anahtarı uygulama üretir.
/// </summary>
public interface IPlayerDocumentStore
{
    Task Save(string key, byte[] encryptedContent, CancellationToken ct);

    /// <summary>Yoksa null.</summary>
    Task<byte[]?> Read(string key, CancellationToken ct);

    /// <summary>Dosyayı siler; yoksa sessizce döner (tekrar çalıştırılabilir).</summary>
    Task Delete(string key, CancellationToken ct);
}
