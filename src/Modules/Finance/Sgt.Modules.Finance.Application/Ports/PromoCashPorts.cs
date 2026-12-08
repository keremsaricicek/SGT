using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IPromoCashRepository
{
    Task<PromoCashMovement?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Kaydı ve denetim olayını (outbox) birlikte ekler; Commit ile yazılır.</summary>
    void Add(PromoCashMovement movement);

    /// <summary>Hareket satırını kilitler (açık transaction; Commit tamamlar). Eşzamanlı ikinci "uygula" bekler ve güncel durumu okur.</summary>
    Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Pending kaydı Applied yapar (tek yönlü); kayıt yok ya da Pending değilse <c>ConcurrencyConflictException</c> (birim geri alınır).</summary>
    Task MarkApplied(PromoCashMovement original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct);
}

public sealed record PromoCashFilter(PromoCashStatus? Status, PromoCashKind? Kind, DateTimeOffset? BeforeReceivedAt, Guid? BeforeId, int Take);

public sealed record PromoCashView(
    Guid Id, string Kind, Guid SourceId, Guid? TournamentId, Guid PlayerId, string Currency, decimal Amount, decimal? TryAmount, string Status, string? ErrorCode,
    Guid? ShiftId, DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt, DateTimeOffset? ResolvedAt);

public interface IPromoCashQuery
{
    /// <summary>Filtre SQL'de, sayfalama (ReceivedAt azalan, Id azalan) <c>Take</c>'ten önce.</summary>
    Task<IReadOnlyList<PromoCashView>> List(TenantId tenantId, PromoCashFilter filter, CancellationToken ct);
}
