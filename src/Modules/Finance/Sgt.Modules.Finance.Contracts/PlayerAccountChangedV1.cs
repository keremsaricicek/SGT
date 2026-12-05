using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Contracts;

public sealed record AccountLineDto(string Holder, string Instrument, string Currency, decimal Amount);

/// <summary>
/// Oyuncu hesabında istek, onay veya red oldu (Spec 017 KK12). Denetime düşer.
/// Kind: BuyIn, PlaqueExchange, HandResult, CashOut, Discount, MarkerIssue, MarkerRepayment, CryptoPurchase, ChipAdjustment (chip getirme/çekme: dört gözlü, Amount işaretli). Change: Requested, Approved, Rejected, Flagged (tamamlanmış işlem eşik aştığı için incelemeye işaretlendi; ör. el sonu günlük kazanç toplamı).
/// Amount: HandResult'ta işaretli. DiscountPercent ve LossBase yalnız Discount'ta dolu (kullanılan oran ve net kayıp).
/// Lines: onaylanınca yazılan defter satırları (istekte boş). Oyuncu kimliği vardır; ad ve kart bilgisi yoktur.
/// </summary>
public sealed record PlayerAccountChangedV1(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    TenantId TenantId,
    AuditContext Audit,
    Guid TransactionId,
    Guid PlayerId,
    string Kind,
    string Change,
    string Instrument,
    string Currency,
    decimal Amount,
    Guid? ShiftId,
    string? TableCode,
    bool SecondApprovalRequired,
    decimal? DiscountPercent,
    decimal? LossBase,
    IReadOnlyList<AccountLineDto> Lines) : IAuditableEvent
{
    public string Summary => $"Oyuncu hesabı işlemi {TransactionId}: {Kind} {Change}";
}
