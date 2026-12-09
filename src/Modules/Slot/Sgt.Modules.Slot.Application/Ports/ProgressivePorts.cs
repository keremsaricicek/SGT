using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Ports;

public interface IProgressiveRepository
{
    Task<ProgressiveJackpot?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct);

    Task<IReadOnlyList<ProgressiveJackpot>> List(TenantId tenantId, int take, CancellationToken ct);

    void Add(ProgressiveJackpot jackpot);

    /// <summary>Okunmuş (izlenen) jackpot'un bakiye ve durum alanlarını yazar.</summary>
    void Update(ProgressiveJackpot jackpot);

    Task<ProgressiveMovement?> GetMovement(TenantId tenantId, ProgressiveMovementKind kind, Guid requestId, CancellationToken ct);

    Task<IReadOnlyList<ProgressiveMovement>> Movements(TenantId tenantId, Guid jackpotId, int take, CancellationToken ct);

    void AddMovement(ProgressiveMovement movement);

    Task<ProgressiveHit?> GetHit(TenantId tenantId, Guid hitId, CancellationToken ct);

    Task<bool> HasPendingHit(TenantId tenantId, Guid jackpotId, CancellationToken ct);

    Task<IReadOnlyList<ProgressiveHit>> ListHits(TenantId tenantId, bool pendingOnly, int take, CancellationToken ct);

    void AddHit(ProgressiveHit hit);

    void UpdateHit(ProgressiveHit hit);
}
