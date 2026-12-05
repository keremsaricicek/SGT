using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Contracts;

/// <summary>
/// S Slot'ta denetlenecek işlem (makine tanımı, elle giriş, içe aktarma özeti, düzeltme, arıza/bakım, uyarı onayı).
/// Sayaç verisi S Plus'a ayrı olarak GamingFloor.Contracts.SlotMetersReportedV1 ile gider (tek giriş sözleşmesi).
/// </summary>
public sealed record SlotChangedV1(
    Guid EventId, Guid CorrelationId, DateTimeOffset OccurredAt, TenantId TenantId, AuditContext Audit, string Kind, string Detail) : IAuditableEvent
{
    public string Summary => $"S Slot: {Kind} {Detail}".TrimEnd();
}
