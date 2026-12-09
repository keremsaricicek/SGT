using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>Receipt: folio'da alınan nakit (çekmeceye girer). Refund: alınmış nakit ödemenin iadesi (çekmeceden çıkar).</summary>
public enum HotelCashKind
{
    Receipt,
    Refund,
}

/// <summary>
/// Pending: işlem yapan kullanıcının açık vardiyası yok (ya da iade için çekmece yetmedi); nakit henüz çekmeceye yazılmadı, kasiyer uygular.
/// Applied: açık vardiya + çekmeceye yazıldı. Rejected: kalıcı neden (ör. desteklenmeyen para birimi); kayıt görünür kalır.
/// </summary>
public enum HotelCashStatus
{
    Pending,
    Applied,
    Rejected,
}

/// <summary>
/// Otel (S Vista) folio'sundaki nakit hareketinin Finance'teki kaydı. Kimliği (tenant, tür, kaynak) üçlüsünden deterministiktir (Receipt: ödeme kimliği,
/// Refund: ters kayıt kimliği); Id = çekmece işlem kimliği. Tutar ödemenin ALINDIĞI para birimindedir (kasaya giren fiziksel nakit). Kayıt silinmez;
/// yalnız Pending'den Applied'a tek yönlü karar alanları yazılır (tetikleyici zorlar).
/// </summary>
public sealed record HotelCashMovement(
    TenantId TenantId, Guid Id, HotelCashKind Kind, Guid SourceId, Guid FolioId, bool IsDeposit, Money Amount, AuditContext Audit, DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt, HotelCashStatus Status, Guid? ShiftId = null, string? ErrorCode = null, DateTimeOffset? ResolvedAt = null);
