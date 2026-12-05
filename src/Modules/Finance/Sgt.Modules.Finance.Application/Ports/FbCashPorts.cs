using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Ports;

public interface IFbCashReceiptRepository
{
    Task<FbCashReceipt?> Get(TenantId tenantId, Guid paymentId, CancellationToken ct);

    /// <summary>Kaydı ve denetim olayını (outbox) birlikte ekler; Commit ile yazılır. Durum Pending, Applied veya Rejected olabilir.</summary>
    void Add(FbCashReceipt receipt);

    /// <summary>Tahsilat satırını kilitler (açık transaction; Commit tamamlar). Eşzamanlı ikinci "uygula" bekler ve güncel durumu okur.</summary>
    Task LockForApply(TenantId tenantId, Guid paymentId, CancellationToken ct);

    /// <summary>Pending kaydı Applied yapar (tek yönlü); kayıt yok ya da Pending değilse <c>ConcurrencyConflictException</c> (birim geri alınır) ve denetim olayını (outbox) ekler; Commit ile yazılır.</summary>
    Task MarkApplied(FbCashReceipt original, Guid shiftId, AuditContext audit, DateTimeOffset at, CancellationToken ct);
}

public sealed record FbCashReceiptFilter(FbCashReceiptStatus? Status, DateTimeOffset? BeforeReceivedAt, Guid? BeforeId, int Take);

public sealed record FbCashReceiptView(
    Guid PaymentId, Guid TabId, string Currency, decimal Amount, string Status, string? ErrorCode, Guid? ShiftId, DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt, DateTimeOffset? ResolvedAt);

public interface IFbCashReceiptQuery
{
    /// <summary>Filtre SQL'de, sayfalama (ReceivedAt azalan, PaymentId azalan) <c>Take</c>'ten önce.</summary>
    Task<IReadOnlyList<FbCashReceiptView>> List(TenantId tenantId, FbCashReceiptFilter filter, CancellationToken ct);
}
