namespace Sgt.BuildingBlocks;

/// <summary>
/// Dört göz onayı bekleyen tek bir talep (ortak onay kutusu satırı). Karar kendi modülünün ucuna verilir:
/// <see cref="DecisionPath"/> (POST, gövde <c>{ approve, reasonCode }</c>) ve <see cref="ApprovePermission"/> ile. Kişisel veri taşımaz.
/// </summary>
public sealed record PendingApproval(
    string Module,
    string Kind,
    Guid Id,
    string Summary,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    string? Currency,
    decimal? Amount,
    string ApprovePermission,
    string DecisionPath);

/// <summary>Sayfalama imleci: (RequestedAt, Id) artan sırada bir sonraki kayıtlar.</summary>
public sealed record PendingApprovalCursor(DateTimeOffset RequestedAt, Guid Id);

/// <summary>
/// Bir modülün bekleyen dört göz taleplerini ortak onay kutusuna açan arayüz (modül kendi tablosunu okur; başka modülün içine girilmez).
/// Uygulama sırası (RequestedAt, Id) artan olmalı; imleç ve tenant süzgeci SQL'de uygulanır.
/// </summary>
public interface IPendingApprovalSource
{
    string Module { get; }

    Task<IReadOnlyList<PendingApproval>> List(TenantId tenantId, PendingApprovalCursor? after, int take, CancellationToken ct);
}
