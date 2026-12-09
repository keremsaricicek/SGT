using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.FoodBeverage.Contracts;

namespace Sgt.Modules.Finance.Application.FbCash;

/// <summary>
/// F&B adisyonunda tahsil edilen nakdi (FbCashReceivedV1) tahsil eden kullanıcının AÇIK vardiyasına ve çekmecesine yazar (Spec 033 KK3).
/// Ödeme kimliği hem çekmece işlem kimliği hem tekrar tüketim anahtarıdır; inbox ikinci güvencedir. Açık vardiya yoksa nakit KAYBOLMAZ:
/// "Pending" kayıt yazılır ve kasiyer <see cref="ApplyFbCashHandler"/> ile uygular. Kalıcı neden (ör. desteklenmeyen para birimi) "Rejected" olarak
/// görünür kalır. Her durum denetim olayı üretir. Geçici hata (eşzamanlılık çakışması) fırlatılır, outbox yeniden dener.
/// </summary>
public sealed class FbCashReceivedConsumer(IFbCashReceiptRepository receipts, IShiftRepository shifts, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork, IClock clock)
    : IIntegrationEventHandler<FbCashReceivedV1>
{
    private const string HandlerName = nameof(FbCashReceivedConsumer);
    private const string UnknownCurrency = "XXX";
    private const decimal MaxStorable = 1_000_000_000_000_000m; // numeric(18,2) sınırı

    public async Task Handle(FbCashReceivedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        if (await receipts.Get(e.TenantId, e.PaymentId, ct) is null && await shifts.FindTransaction(e.TenantId, e.PaymentId, ct) is null)
        {
            await Record(e, ct);
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }

    private async Task Record(FbCashReceivedV1 e, CancellationToken ct)
    {
        var now = clock.UtcNow;

        // Bozuk olay (geçersiz para birimi kodu, negatif/sıfır/çok ondalıklı/taşan tutar) poison olay olmaz: Money.Of'a ulaşmadan kalıcı neden olarak
        // "Rejected" yazılır ve görünür kalır. Bekleyen kayıt hiçbir zaman uygulanamayacak bir değer taşımaz.
        var currency = e.Currency?.Trim().ToUpperInvariant();
        var storableCurrency = currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper) ? currency : UnknownCurrency;
        var invalid = !SupportedCurrencies.IsSupported(storableCurrency) ? FinanceErrors.UnsupportedCurrency
            : e.Amount <= 0 || decimal.Round(e.Amount, 2) != e.Amount ? FinanceErrors.InvalidAmount
            : null;
        var amount = Money.Of(Math.Abs(e.Amount) < MaxStorable ? decimal.Round(e.Amount, 2) : 0m, storableCurrency);
        FbCashReceipt Receipt(FbCashReceiptStatus status, Guid? shiftId = null, string? error = null) =>
            new(e.TenantId, e.PaymentId, e.TabId, amount, e.Audit, e.OccurredAt, now, status, shiftId, error, status == FbCashReceiptStatus.Pending ? null : now);

        if (invalid is not null)
        {
            receipts.Add(Receipt(FbCashReceiptStatus.Rejected, error: invalid.Code));
            return;
        }

        var shiftId = await shifts.FindOpenShiftId(e.TenantId, e.Audit.Actor, ct);
        var shift = shiftId is { } id ? await shifts.Get(e.TenantId, id, ct) : null;
        if (shift is null)
        {
            receipts.Add(Receipt(FbCashReceiptStatus.Pending));
            return;
        }

        var received = shift.ReceiveFbCash(e.PaymentId, amount, e.Audit, now);
        if (received.IsSuccess)
        {
            receipts.Add(Receipt(FbCashReceiptStatus.Applied, shift.Id));
            return;
        }

        var permanent = received.Error.Code is "Finance.UnsupportedCurrency" or "Finance.InvalidAmount";
        receipts.Add(permanent ? Receipt(FbCashReceiptStatus.Rejected, error: received.Error.Code) : Receipt(FbCashReceiptStatus.Pending));
    }
}
