using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Hotel.Contracts;

namespace Sgt.Modules.Finance.Application.HotelCash;

/// <summary>Hareket kimliği: (tenant, tür, kaynak) → SHA-256'dan GUID; tekrar teslimat aynı kayıt (idempotency). Aynı zamanda çekmece işlem kimliğidir.</summary>
public static class HotelCashIds
{
    public static Guid For(TenantId tenantId, HotelCashKind kind, Guid sourceId)
    {
        var text = Encoding.UTF8.GetBytes($"{tenantId.Value:N}|hotel-cash|{kind}|{sourceId:N}");
        return new Guid(SHA256.HashData(text).AsSpan(0, 16), bigEndian: true);
    }
}

/// <summary>
/// Ortak kayıt mantığı. Yalnız NAKİT (Method Cash) çekmeceye dokunur; kart/havale Finance çekmecesinde hareket değildir. İşlemi yapan kullanıcının AÇIK vardiyası
/// ve çekmecesi varsa nakit orada yazılır; yoksa nakit KAYBOLMAZ: "Pending" kayıt yazılır ve kasiyer <see cref="ApplyHotelCashHandler"/> ile uygular.
/// Bozuk olay (geçersiz para birimi kodu, sıfır/negatif/çok ondalıklı/taşan tutar) poison olay olmaz: Money.Of'a ulaşmadan "Rejected" yazılır, görünür kalır.
/// İade çekmecede yetmezse (geçici) Pending kalır.
/// </summary>
public sealed class HotelCashRecorder(IHotelCashRepository movements, IShiftRepository shifts, IClock clock)
{
    private const string UnknownCurrency = "XXX";
    private const decimal MaxStorable = 1_000_000_000_000_000m; // numeric(18,2) sınırı

    public async Task Record(
        TenantId tenantId, HotelCashKind kind, Guid sourceId, Guid folioId, bool isDeposit, string? rawCurrency, decimal rawAmount, AuditContext audit, DateTimeOffset occurredAt,
        CancellationToken ct)
    {
        var id = HotelCashIds.For(tenantId, kind, sourceId);
        if (await movements.Get(tenantId, id, ct) is not null || await shifts.FindTransaction(tenantId, id, ct) is not null)
        {
            return;
        }

        var now = clock.UtcNow;
        var currency = rawCurrency?.Trim().ToUpperInvariant();
        var storable = currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper) ? currency : UnknownCurrency;
        var invalid = !SupportedCurrencies.IsSupported(storable) ? FinanceErrors.UnsupportedCurrency
            : rawAmount <= 0 || rawAmount >= MaxStorable || decimal.Round(rawAmount, 2) != rawAmount ? FinanceErrors.InvalidAmount
            : null;
        var amount = Money.Of(Math.Abs(rawAmount) < MaxStorable ? decimal.Round(rawAmount, 2) : 0m, storable);
        HotelCashMovement Movement(HotelCashStatus status, Guid? shiftId = null, string? error = null) =>
            new(tenantId, id, kind, sourceId, folioId, isDeposit, amount, audit, occurredAt, now, status, shiftId, error, status == HotelCashStatus.Pending ? null : now);

        if (invalid is not null)
        {
            movements.Add(Movement(HotelCashStatus.Rejected, error: invalid.Code));
            return;
        }

        var shiftId = await shifts.FindOpenShiftId(tenantId, audit.Actor, ct);
        var shift = shiftId is { } open ? await shifts.Get(tenantId, open, ct) : null;
        if (shift is null)
        {
            movements.Add(Movement(HotelCashStatus.Pending));
            return;
        }

        var result = kind == HotelCashKind.Receipt ? shift.ReceiveHotelCash(id, amount, audit, now) : shift.RefundHotelCash(id, amount, audit, now);
        if (result.IsSuccess)
        {
            movements.Add(Movement(HotelCashStatus.Applied, shift.Id));
            return;
        }

        var permanent = result.Error.Code is "Finance.UnsupportedCurrency" or "Finance.InvalidAmount";
        movements.Add(permanent ? Movement(HotelCashStatus.Rejected, error: result.Error.Code) : Movement(HotelCashStatus.Pending));
    }
}

/// <summary>Folio'da alınan ödeme/depozito (HotelPaymentReceivedV1): yalnız nakit çekmeceye girer. Inbox idempotent; ödeme kimliği ikinci güvencedir.</summary>
public sealed class HotelPaymentReceivedCashConsumer(HotelCashRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<HotelPaymentReceivedV1>
{
    private const string HandlerName = nameof(HotelPaymentReceivedCashConsumer);

    public async Task Handle(HotelPaymentReceivedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        if (IsCash(e.Method))
        {
            await recorder.Record(e.TenantId, HotelCashKind.Receipt, e.PaymentId, e.FolioId, e.IsDeposit, e.Currency, e.Amount, e.Audit, e.OccurredAt, ct);
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }

    internal static bool IsCash(string? method) => string.Equals(method?.Trim(), "Cash", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Folio'da iade edilen ödeme (HotelPaymentRefundedV1): yalnız nakit iadesi çekmeceden çıkar. Kaynak kimliği ters kayıt kimliğidir.</summary>
public sealed class HotelPaymentRefundedCashConsumer(HotelCashRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<HotelPaymentRefundedV1>
{
    private const string HandlerName = nameof(HotelPaymentRefundedCashConsumer);

    public async Task Handle(HotelPaymentRefundedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        if (HotelPaymentReceivedCashConsumer.IsCash(e.Method))
        {
            await recorder.Record(e.TenantId, HotelCashKind.Refund, e.ReversalId, e.FolioId, false, e.Currency, e.Amount, e.Audit, e.OccurredAt, ct);
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}
