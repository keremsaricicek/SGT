using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// F&B nakit tahsilatının durumu. Pending: tahsil eden kullanıcının açık vardiyası yok, nakit henüz bir çekmeceye yazılmadı (kasiyer uygular).
/// Applied: açık vardiya + çekmeceye yazıldı. Rejected: kalıcı neden (ör. desteklenmeyen para birimi); kayıt görünür kalır.
/// </summary>
public enum FbCashReceiptStatus
{
    Pending,
    Applied,
    Rejected,
}

/// <summary>
/// F&B adisyonunda tahsil edilen nakdin Finance'teki kaydı. Kimliği F&B ödeme kimliğidir (PaymentId; idempotency). Kayıt silinmez;
/// yalnız Pending'den Applied/Rejected'a tek yönlü karar alanları yazılır (tetikleyici zorlar). Applied ise çekmece işlemi
/// (TransactionId = PaymentId) ve vardiya (ShiftId) bağlıdır.
/// </summary>
public sealed record FbCashReceipt(
    TenantId TenantId, Guid PaymentId, Guid TabId, Money Amount, AuditContext Audit, DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt,
    FbCashReceiptStatus Status, Guid? ShiftId = null, string? ErrorCode = null, DateTimeOffset? ResolvedAt = null);
