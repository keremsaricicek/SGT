using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Finance.Application.PromoCash;

/// <summary>Hareket kimliği: (tenant, tür, kaynak) → SHA-256'dan GUID; tekrar teslimat aynı kayıt (idempotency). Aynı zamanda çekmece işlem kimliğidir.</summary>
public static class PromoCashIds
{
    public static Guid For(TenantId tenantId, PromoCashKind kind, Guid sourceId) => Hash($"{tenantId.Value:N}|promo-cash|{kind}|{sourceId:N}");

    /// <summary>Ödül kaynağı: turnuva + yer için deterministik anahtar.</summary>
    public static Guid PrizeSource(Guid tournamentId, int place) => Hash($"prize|{tournamentId:N}|{place}");

    private static Guid Hash(string text) => new(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16), bigEndian: true);
}

/// <summary>Çekmeceye yazım: türe göre vardiya yöntemi.</summary>
public static class PromoCashPosting
{
    public static Result<CageTransaction> Post(CashierShift shift, PromoCashMovement m, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(m);
        return m.Kind switch
        {
            PromoCashKind.EntryFee => shift.ReceiveTournamentEntryFee(m.Id, m.Amount, audit, at),
            PromoCashKind.EntryFeeRefund => shift.RefundTournamentEntryFee(m.Id, m.Amount, audit, at),
            PromoCashKind.Prize => shift.PayTournamentPrize(m.Id, m.Amount, audit, at),
            _ => throw new InvalidOperationException("Free play çekmeceye yazılmaz."),
        };
    }
}

/// <summary>
/// Ortak kayıt mantığı. Giriş ücreti: işlemi yapanın AÇIK vardiyası varsa çekmeceye yazılır, yoksa görünür Pending. Nakit ÇIKIŞLARI (iade, ödül) her zaman Pending kalır
/// ve olayı başlatandan farklı bir kasiyer uygular (dört göz). Free play nakde dokunmaz: maliyet kaydı olarak Applied yazılır. Bozuk olay (geçersiz para birimi,
/// sıfır/negatif/çok ondalıklı/taşan/üst sınırı aşan tutar) poison olay olmaz: Rejected yazılır.
/// </summary>
public sealed class PromoCashRecorder(IPromoCashRepository movements, IShiftRepository shifts, IClock clock)
{
    /// <summary>Tek işlem üst sınırı (para biriminin kendi biriminde).</summary>
    public const decimal Ceiling = 10_000_000m;

    private const string UnknownCurrency = "XXX";

    public async Task Record(
        TenantId tenantId, PromoCashKind kind, Guid sourceId, Guid? tournamentId, Guid playerId, string? rawCurrency, decimal rawAmount, decimal? rawTryAmount,
        AuditContext audit, DateTimeOffset occurredAt, CancellationToken ct)
    {
        var id = PromoCashIds.For(tenantId, kind, sourceId);
        if (await movements.Get(tenantId, id, ct) is not null || await shifts.FindTransaction(tenantId, id, ct) is not null)
        {
            return;
        }

        var now = clock.UtcNow;
        var currency = rawCurrency?.Trim().ToUpperInvariant();
        var storable = currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper) ? currency : UnknownCurrency;
        var inRange = rawAmount > 0 && rawAmount <= Ceiling;
        var invalid = !SupportedCurrencies.IsSupported(storable) ? FinanceErrors.UnsupportedCurrency
            : rawAmount > Ceiling ? FinanceErrors.PromoCashAboveCeiling
            : !inRange || decimal.Round(rawAmount, 2) != rawAmount ? FinanceErrors.InvalidAmount
            : kind == PromoCashKind.FreePlay && (rawTryAmount is not > 0 || rawTryAmount > Ceiling * 1_000m || decimal.Round(rawTryAmount.Value, 2) != rawTryAmount) ? FinanceErrors.InvalidAmount
            : null;
        var amount = Money.Of(inRange ? decimal.Round(rawAmount, 2) : 0m, storable);
        var tryAmount = kind == PromoCashKind.FreePlay && invalid is null ? rawTryAmount : null;
        PromoCashMovement Movement(PromoCashStatus status, Guid? shiftId = null, string? error = null) =>
            new(tenantId, id, kind, sourceId, tournamentId, playerId, amount, tryAmount, audit, occurredAt, now, status, shiftId, error, status == PromoCashStatus.Pending ? null : now);

        if (invalid is not null)
        {
            movements.Add(Movement(PromoCashStatus.Rejected, error: invalid.Code));
            return;
        }

        if (kind == PromoCashKind.FreePlay)
        {
            movements.Add(Movement(PromoCashStatus.Applied));
            return;
        }

        var pending = Movement(PromoCashStatus.Pending);
        if (pending.IsOutflow)
        {
            movements.Add(pending);
            return;
        }

        var shiftId = await shifts.FindOpenShiftId(tenantId, audit.Actor, ct);
        var shift = shiftId is { } open ? await shifts.Get(tenantId, open, ct) : null;
        if (shift is not null && PromoCashPosting.Post(shift, pending, audit, now).IsSuccess)
        {
            movements.Add(Movement(PromoCashStatus.Applied, shift.Id));
            return;
        }

        movements.Add(pending);
    }
}

/// <summary>Ortak tüketici gövdesi: inbox idempotency + tek commit.</summary>
internal static class PromoCashConsumerBase
{
    public static async Task Run(IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork, Guid eventId, string handler, Func<Task> work, CancellationToken ct)
    {
        if (await inbox.AlreadyProcessed(eventId, handler, ct))
        {
            return;
        }

        await work();
        inbox.MarkProcessed(eventId, handler);
        await unitOfWork.Commit(ct);
    }
}

/// <summary>Turnuva giriş ücreti tahsil edildi: nakit girişi. Kaynak kayıt kimliği.</summary>
public sealed class TournamentEntryFeeCollectedCashConsumer(PromoCashRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<TournamentEntryFeeCollectedV1>
{
    public Task Handle(TournamentEntryFeeCollectedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return PromoCashConsumerBase.Run(inbox, unitOfWork, e.EventId, nameof(TournamentEntryFeeCollectedCashConsumer),
            () => recorder.Record(e.TenantId, PromoCashKind.EntryFee, e.RegistrationId, e.TournamentId, e.PlayerId, e.Currency, e.Amount, null, e.Audit, e.OccurredAt, ct), ct);
    }
}

/// <summary>Giriş ücreti iadesi: nakit çıkışı (Pending, farklı kasiyer uygular). Asıl tahsilat kaydı yoksa olay yeniden denenir (sıra gecikmesi), sonunda dead-letter.</summary>
public sealed class TournamentEntryFeeRefundedCashConsumer(PromoCashRecorder recorder, IPromoCashRepository movements, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork)
    : IIntegrationEventHandler<TournamentEntryFeeRefundedV1>
{
    public Task Handle(TournamentEntryFeeRefundedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return PromoCashConsumerBase.Run(inbox, unitOfWork, e.EventId, nameof(TournamentEntryFeeRefundedCashConsumer), async () =>
        {
            var feeId = PromoCashIds.For(e.TenantId, PromoCashKind.EntryFee, e.RegistrationId);
            var fee = await movements.Get(e.TenantId, feeId, ct)
                ?? throw new InvalidOperationException($"Turnuva iadesi için giriş ücreti kaydı henüz yok: {e.RegistrationId}");
            if (fee.Amount.Currency != e.Currency?.Trim().ToUpperInvariant() || e.Amount > fee.Amount.Amount)
            {
                await recorder.Record(e.TenantId, PromoCashKind.EntryFeeRefund, e.RegistrationId, e.TournamentId, e.PlayerId, e.Currency, 0m, null, e.Audit, e.OccurredAt, ct); // Rejected (InvalidAmount)
                return;
            }

            await recorder.Record(e.TenantId, PromoCashKind.EntryFeeRefund, e.RegistrationId, e.TournamentId, e.PlayerId, e.Currency, e.Amount, null, e.Audit, e.OccurredAt, ct);
        }, ct);
    }
}

/// <summary>Turnuva ödülü kesinleşti: nakit çıkışı (Pending, farklı kasiyer uygular). Kaynak (turnuva, yer).</summary>
public sealed class TournamentPrizeAwardedCashConsumer(PromoCashRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<TournamentPrizeAwardedV1>
{
    public Task Handle(TournamentPrizeAwardedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return PromoCashConsumerBase.Run(inbox, unitOfWork, e.EventId, nameof(TournamentPrizeAwardedCashConsumer),
            () => recorder.Record(e.TenantId, PromoCashKind.Prize, PromoCashIds.PrizeSource(e.TournamentId, e.Place), e.TournamentId, e.PlayerId, e.Currency, e.Amount, null, e.Audit, e.OccurredAt, ct), ct);
    }
}

/// <summary>Free play kullanıldı: nakit etkisi yok, promosyon maliyeti kaydı. Kaynak kupon kimliği.</summary>
public sealed class FreePlayRedeemedCostConsumer(PromoCashRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<FreePlayRedeemedV1>
{
    public Task Handle(FreePlayRedeemedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        return PromoCashConsumerBase.Run(inbox, unitOfWork, e.EventId, nameof(FreePlayRedeemedCostConsumer),
            () => recorder.Record(e.TenantId, PromoCashKind.FreePlay, e.CouponId, null, e.PlayerId, e.Currency, e.Amount, e.TryAmount, e.Audit, e.OccurredAt, ct), ct);
    }
}
