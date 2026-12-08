using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// EntryFee: turnuva giriş ücreti nakit girişi. EntryFeeRefund: başlamamış turnuvadan çekilenin iadesi (çıkış). Prize: dört göz onaylı ödül (çıkış).
/// FreePlay: free play kuponu kullanımı; NAKİT ETKİSİ YOKTUR, yalnız promosyon maliyeti kaydıdır (çekmeceye dokunmaz).
/// </summary>
public enum PromoCashKind
{
    EntryFee,
    EntryFeeRefund,
    Prize,
    FreePlay,
}

/// <summary>
/// Pending: nakit henüz çekmeceye yazılmadı (açık vardiya yok ya da çıkış için farklı kasiyer bekleniyor). Applied: çekmeceye yazıldı (FreePlay için: maliyet kaydedildi,
/// vardiya yok). Rejected: kalıcı neden (geçersiz para birimi/tutar, üst sınır); kayıt görünür kalır.
/// </summary>
public enum PromoCashStatus
{
    Pending,
    Applied,
    Rejected,
}

/// <summary>
/// Loyalty'nin (turnuva, free play) para olaylarının Finance'teki kaydı. Kimlik (tenant, tür, kaynak) üçlüsünden deterministiktir; Id = çekmece işlem kimliği.
/// Kaynak: EntryFee/EntryFeeRefund için kayıt kimliği, Prize için (turnuva, yer), FreePlay için kupon kimliği. Kayıt silinmez; yalnız Pending'den Applied'a
/// tek yönlü karar alanları yazılır (tetikleyici zorlar). TryAmount yalnız FreePlay'de (kullanılan kurla TRY karşılığı).
/// </summary>
public sealed record PromoCashMovement(
    TenantId TenantId, Guid Id, PromoCashKind Kind, Guid SourceId, Guid? TournamentId, Guid PlayerId, Money Amount, decimal? TryAmount, AuditContext Audit,
    DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt, PromoCashStatus Status, Guid? ShiftId = null, string? ErrorCode = null, DateTimeOffset? ResolvedAt = null)
{
    /// <summary>Çekmeceden nakit çıkışı olan türler: olayı başlatandan farklı kasiyer uygular.</summary>
    public bool IsOutflow => Kind is PromoCashKind.EntryFeeRefund or PromoCashKind.Prize;
}
