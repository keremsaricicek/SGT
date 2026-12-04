using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Ports;

public sealed record SourceKeyInfo(string Key, string Description);

/// <summary>Bir olay tüketicisinin ürettiği kaynak anahtarları. Yeni olay = yeni tüketici sınıfı (K1).</summary>
public interface IPostingSource
{
    IReadOnlyList<SourceKeyInfo> Keys { get; }
}

public interface ISourceKeyCatalog
{
    IReadOnlyList<SourceKeyInfo> All { get; }

    bool Contains(string key);
}

/// <summary>Olaydan çıkan tek bir muhasebe gerçeği: anahtar, para birimi, işaretli tutar, açıklama (kişisel veri yok).</summary>
public sealed record SourceFact(string Key, string Currency, decimal Amount, string Description);

public sealed record PostingBatch(TenantId TenantId, Guid SourceEventId, DateTimeOffset OccurredAt, AuditContext Audit, IReadOnlyList<SourceFact> Facts);

public interface IAutoPoster
{
    /// <summary>Her gerçek için yevmiye yazar veya askıya alır; tekrar çağrı etkisizdir. Commit çağırana aittir.</summary>
    Task Post(PostingBatch batch, CancellationToken ct);
}
