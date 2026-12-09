using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Modules.Slot.Application;

/// <summary>Denetim olayı kurucusu. Özet hassas veri taşımaz; kişisel veri yalnızca açıklama alanlarına girilmez.</summary>
internal static class SlotAuditEvents
{
    public static SlotChangedV1 Change(TenantId tenantId, AuditContext audit, string kind, string detail, DateTimeOffset at) =>
        new(Guid.NewGuid(), audit.CorrelationId, at, tenantId, audit, kind, detail);
}
