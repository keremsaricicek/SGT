using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Reddedilen el sonucunun durumu. Retryable: geçici neden (hesapta chip yok, masa stoğu yok, oyuncu bulunamadı); düzeldikten sonra yeniden uygulanır.
/// Rejected: kalıcı neden (kısıtlı oyuncu, geçersiz veri, tavan); yeniden uygulanmaz. Applied: yeniden uygulandı, hesaba işlendi.
/// </summary>
public enum RejectedHandStatus
{
    Retryable,
    Rejected,
    Applied,
}

/// <summary>
/// Oyuncu hesabına işlenemeyen el sonucunun kaydı (Spec 019). Kimliği el sonucu isteğinin RequestId'sidir. Kayıt değişmez; yalnız Retryable'dan
/// Applied/Rejected'a tek yönlü karar alanları (tetikleyici zorlar). Bet: el bahsi (yeniden uygulamada işaretleme için); bilinmiyorsa null.
/// </summary>
public sealed record RejectedHandResult(
    TenantId TenantId, Guid RequestId, Guid PlayerId, string TableCode, string Currency, decimal ChipDelta, string ErrorCode, AuditContext Audit,
    DateTimeOffset OccurredAt, DateTimeOffset RejectedAt, RejectedHandStatus Status, decimal? Bet = null,
    AuditContext? ResolvedAudit = null, DateTimeOffset? ResolvedAt = null, string Kind = RejectedHandResult.HandKind)
{
    /// <summary>Reddedilen giriş türü: "Hand" (el sonucu) veya "Adjustment" (chip getirme/çekme).</summary>
    public const string HandKind = "Hand";

    public const string AdjustmentKind = "Adjustment";

    /// <summary>Geçici hata kodları: neden sonradan ortadan kalkabilir. Diğer her iş kuralı reddi kalıcıdır.</summary>
    public static bool IsTemporary(string errorCode) =>
        errorCode is "Finance.AccountInsufficient" or "Finance.TableInsufficient" or "Finance.PlayerNotFound";

    public static RejectedHandStatus StatusFor(string errorCode) => IsTemporary(errorCode) ? RejectedHandStatus.Retryable : RejectedHandStatus.Rejected;
}
