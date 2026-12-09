using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Contracts;

/// <summary>
/// Kimlik doğrulama sorgusu (salt okuma): verilen belge numarası oyuncunun kayıtlı belgesiyle aynı mı. Numara kişisel veridir; karşılaştırma kör indeksle yapılır,
/// sonuç yalnızca evet/hayırdır (numara geri verilmez, loglanmaz). Otel misafir-oyuncu bağı bunu kullanır.
/// </summary>
public interface IPlayerDocumentMatchQuery
{
    /// <summary>Oyuncu yoksa veya belge eşleşmezse false.</summary>
    Task<bool> Matches(TenantId tenantId, Guid playerId, string documentNumber, CancellationToken ct);
}
