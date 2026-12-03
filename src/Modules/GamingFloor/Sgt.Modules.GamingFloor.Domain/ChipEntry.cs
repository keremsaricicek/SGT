using Sgt.BuildingBlocks;

namespace Sgt.Modules.GamingFloor.Domain;

public enum ChipEntryKind
{
    /// <summary>El sonu: bahis + chip değişimi (Spec 027 KK3).</summary>
    Hand,

    /// <summary>Oyuncu masaya chip getirdi/çekti; el sayılmaz (Spec 027 KK4).</summary>
    Adjustment,
}

/// <summary>
/// Rating'e yazılan değişmez chip kaydı (append-only). RequestId istemci idempotency anahtarıdır.
/// HandNumber ve TotalBetAfter kayıt anındaki rating durumudur; tekrar istekte bunlar döner.
/// </summary>
public sealed record ChipEntry(
    Guid Id, Guid RatingId, Guid RequestId, ChipEntryKind Kind, decimal Bet, decimal ChipDelta, decimal ChipsAfter,
    decimal TotalBetAfter, int HandNumber, AuditContext Audit, DateTimeOffset At)
{
    public bool SameContentAs(Guid ratingId, ChipEntryKind kind, decimal bet, decimal chipDelta) =>
        RatingId == ratingId && Kind == kind && Bet == bet && ChipDelta == chipDelta;
}
