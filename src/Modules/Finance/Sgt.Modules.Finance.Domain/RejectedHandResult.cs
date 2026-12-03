using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>Oyuncu hesabına işlenemeyen el sonucunun değişmez kaydı (Spec 019). Kimliği el sonucu isteğinin RequestId'sidir.</summary>
public sealed record RejectedHandResult(
    TenantId TenantId, Guid RequestId, Guid PlayerId, string TableCode, string Currency, decimal ChipDelta, string ErrorCode, AuditContext Audit,
    DateTimeOffset OccurredAt, DateTimeOffset RejectedAt);
