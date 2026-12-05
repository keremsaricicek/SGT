using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IHotelCashRepository
{
    Task<HotelCashMovement?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Kaydı ve denetim olayını (outbox) birlikte ekler; Commit ile yazılır. Durum Pending, Applied veya Rejected olabilir.</summary>
    void Add(HotelCashMovement movement);

    /// <summary>Hareket satırını kilitler (açık transaction; Commit tamamlar). Eşzamanlı ikinci "uygula" bekler ve güncel durumu okur.</summary>
    Task LockForApply(TenantId tenantId, Guid id, CancellationToken ct);

    /// <summary>Pending kaydı Applied yapar (tek yönlü); kayıt yok ya da Pending değilse <c>ConcurrencyConflictException</c> (birim geri alınır) ve denetim olayını (outbox) ekler; Commit ile yazılır.</summary>
    Task MarkApplied(HotelCashMovement original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct);
}

public sealed record HotelCashFilter(HotelCashStatus? Status, DateTimeOffset? BeforeReceivedAt, Guid? BeforeId, int Take);

public sealed record HotelCashView(
    Guid Id, string Kind, Guid FolioId, Guid SourceId, bool IsDeposit, string Currency, decimal Amount, string Status, string? ErrorCode, Guid? ShiftId,
    DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt, DateTimeOffset? ResolvedAt);

public interface IHotelCashQuery
{
    /// <summary>Filtre SQL'de, sayfalama (ReceivedAt azalan, Id azalan) <c>Take</c>'ten önce.</summary>
    Task<IReadOnlyList<HotelCashView>> List(TenantId tenantId, HotelCashFilter filter, CancellationToken ct);
}
