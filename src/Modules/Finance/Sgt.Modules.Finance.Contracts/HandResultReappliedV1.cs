using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>
/// Geçici nedenle reddedilmiş el sonucu (<c>HandResultRejectedV1</c>, Retryable) yeniden uygulandı (Spec 019): Outcome = "Applied" (hesaba işlendi) veya
/// "Rejected" (yeniden denemede kalıcı bir nedenle reddedildi, ErrorCode dolu). Audit, yeniden uygulamayı yapan kullanıcıdır. Kişisel veri yoktur.
/// </summary>
public sealed record HandResultReappliedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid RequestId,
    Guid PlayerId,
    string Outcome,
    string? ErrorCode) : IAuditableEvent
{
    public string Summary => $"Reddedilen el sonucu yeniden uygulandı: {Outcome}{(ErrorCode is null ? string.Empty : $" ({ErrorCode})")}";
}
