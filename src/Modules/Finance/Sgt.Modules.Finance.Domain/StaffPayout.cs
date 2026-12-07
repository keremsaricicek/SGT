using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum StaffPayoutKind
{
    Payroll,
    Advance,

    /// <summary>Slot el ödemesi (handpay/jackpot): oyuncuya net tutar; kaynak Slot'ta dört gözle onaylanmıştır. Yalnız nakit (Cash) ödenir.</summary>
    Handpay,
}

public enum StaffPayoutMethod
{
    Cash,
    Bank,
}

/// <summary>
/// Pending: ödeme yükümlülüğü kaydedildi, henüz ödenmedi (kasiyer nakit öder ya da banka ödemesini işaretler). Applied: nakit açık vardiya + çekmeceden
/// çıktı veya banka ödemesi işaretlendi. Rejected: kalıcı neden (ör. desteklenmeyen para birimi); görünür kalır.
/// </summary>
public enum StaffPayoutStatus
{
    Pending,
    Applied,
    Rejected,
}

/// <summary>
/// İK'dan gelen personel ödemesinin (bordro net toplamı / avans) Finance'teki kaydı. Kimliği (kaynak türü, kaynak kimliği, para birimi) üçlüsünden
/// deterministiktir (idempotency; Id = çekmece işlem kimliği). Method yalnız Applied'da dolu; Cash ise ShiftId dolu. Kayıt silinmez; yalnız Pending'den
/// Applied'a tek yönlü karar alanları yazılır (tetikleyici zorlar).
/// </summary>
public sealed record StaffPayout(
    TenantId TenantId, Guid Id, StaffPayoutKind Kind, Guid SourceId, Money Amount, AuditContext Audit, DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt,
    StaffPayoutStatus Status, StaffPayoutMethod? Method = null, Guid? ShiftId = null, string? ErrorCode = null, DateTimeOffset? ResolvedAt = null);
