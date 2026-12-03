using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IRejectedHandRepository
{
    Task<bool> Exists(TenantId tenantId, Guid requestId, CancellationToken ct);

    /// <summary>Kaydı ve denetim olayını (outbox) birlikte ekler; Commit ile yazılır.</summary>
    void Add(RejectedHandResult rejected);
}
