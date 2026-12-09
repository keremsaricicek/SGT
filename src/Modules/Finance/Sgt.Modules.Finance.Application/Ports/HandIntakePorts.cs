using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IRejectedHandRepository
{
    Task<bool> Exists(TenantId tenantId, Guid requestId, CancellationToken ct);

    Task<RejectedHandResult?> Get(TenantId tenantId, Guid requestId, CancellationToken ct);

    /// <summary>Kaydı ve denetim olayını (outbox) birlikte ekler; Commit ile yazılır.</summary>
    void Add(RejectedHandResult rejected);

    /// <summary>
    /// Retryable kaydı Applied/Rejected'a çevirir (tek yönlü; zaten karara bağlanmışsa etkisiz) ve yeniden uygulama olayını (outbox) ekler; Commit ile yazılır.
    /// errorCode yalnız Rejected'da yeni nedeni taşır.
    /// </summary>
    Task Resolve(RejectedHandResult original, RejectedHandStatus status, string? errorCode, AuditContext audit, DateTimeOffset at, CancellationToken ct);
}

public sealed record RejectedHandFilter(RejectedHandStatus? Status, DateTimeOffset? BeforeRejectedAt, Guid? BeforeId, int Take);

public sealed record RejectedHandView(
    Guid RequestId, Guid PlayerId, string TableCode, string Currency, decimal ChipDelta, string ErrorCode, string Status, DateTimeOffset OccurredAt,
    DateTimeOffset RejectedAt, DateTimeOffset? ResolvedAt, Guid? ResolvedBy);

/// <summary>Bekleyen (Retryable) el sonuçlarının para birimi toplamı; Floor ↔ Finance farkının büyüklüğü (mutabakat sorgusunda).</summary>
public sealed record UnappliedHandLine(string Currency, int Count, decimal ChipDelta);

public interface IRejectedHandQuery
{
    /// <summary>Filtre SQL'de, sayfalama (RejectedAt azalan, RequestId azalan) <c>Take</c>'ten önce.</summary>
    Task<IReadOnlyList<RejectedHandView>> List(TenantId tenantId, RejectedHandFilter filter, CancellationToken ct);
}
