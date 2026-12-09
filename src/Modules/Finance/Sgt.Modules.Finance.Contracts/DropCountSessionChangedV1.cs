using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

/// <summary>Drop sayım oturumu açıldı veya kapandı (Spec 056). Denetime düşer. Change: Opened | Closed. Kişi bilgisi yoktur.</summary>
public sealed record DropCountSessionChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid SessionId,
    DateOnly BusinessDate,
    string Change) : IAuditableEvent
{
    public string Summary => $"Drop sayım oturumu {BusinessDate:yyyy-MM-dd}: {Change}";
}
