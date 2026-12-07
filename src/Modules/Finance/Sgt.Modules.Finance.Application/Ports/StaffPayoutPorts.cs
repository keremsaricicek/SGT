using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IStaffPayoutRepository
{
    Task<StaffPayout?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Kaydı ve denetim olayını (outbox) birlikte ekler; Commit ile yazılır.</summary>
    void Add(StaffPayout payout);

    /// <summary>Ödeme satırını kilitler (açık transaction; Commit tamamlar). Eşzamanlı ikinci "uygula" bekler ve güncel durumu okur.</summary>
    Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Pending kaydı Applied yapar (tek yönlü); kayıt yok ya da Pending değilse <c>ConcurrencyConflictException</c> (birim geri alınır) ve denetim olayını (outbox) ekler; Commit ile yazılır.</summary>
    Task MarkApplied(StaffPayout original, StaffPayoutMethod method, Guid? shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct);
}

public sealed record StaffPayoutFilter(StaffPayoutStatus? Status, DateTimeOffset? BeforeReceivedAt, Guid? BeforeId, int Take, StaffPayoutScope Scope = StaffPayoutScope.Staff);

public sealed record StaffPayoutView(
    Guid Id, string Kind, Guid SourceId, string Currency, decimal Amount, string Status, string? Method, string? ErrorCode, Guid? ShiftId, DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt, DateTimeOffset? ResolvedAt);

public interface IStaffPayoutQuery
{
    /// <summary>Filtre SQL'de, sayfalama (ReceivedAt azalan, Id azalan) <c>Take</c>'ten önce.</summary>
    Task<IReadOnlyList<StaffPayoutView>> List(TenantId tenantId, StaffPayoutFilter filter, CancellationToken ct);
}
