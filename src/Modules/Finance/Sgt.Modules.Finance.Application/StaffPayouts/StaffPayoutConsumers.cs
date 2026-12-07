using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Modules.Finance.Application.StaffPayouts;

/// <summary>Ödeme kaydı kimliği: (tenant, tür, kaynak, para birimi) → SHA-256'dan GUID; tekrar teslimat aynı kayıt (idempotency).</summary>
public static class StaffPayoutIds
{
    public static Guid For(TenantId tenantId, StaffPayoutKind kind, Guid sourceId, string currency)
    {
        var text = Encoding.UTF8.GetBytes($"{tenantId.Value:N}|{kind}|{sourceId:N}|{currency}");
        return new Guid(SHA256.HashData(text).AsSpan(0, 16), bigEndian: true);
    }
}

/// <summary>
/// Ortak kayıt mantığı: bozuk olay (geçersiz para birimi kodu, sıfır/negatif/çok ondalıklı/taşan tutar) poison olay olmaz; Money.Of'a ulaşmadan kalıcı
/// neden olarak "Rejected" yazılır ve görünür kalır. Geçerli olan "Pending" yazılır: nakit ödeme açık vardiya + çekmece kuralıyla ancak kasiyerce
/// <see cref="ApplyStaffPayoutHandler"/> ile yapılır (İK ödemeyi kendisi yapmaz; kayıt kaybolmaz).
/// </summary>
public sealed class StaffPayoutRecorder(IStaffPayoutRepository payouts, IClock clock)
{
    private const string UnknownCurrency = "XXX";
    private const decimal MaxStorable = 1_000_000_000_000_000m; // numeric(18,2) sınırı

    public async Task Record(TenantId tenantId, StaffPayoutKind kind, Guid sourceId, string? rawCurrency, decimal rawAmount, AuditContext audit, DateTimeOffset occurredAt, CancellationToken ct)
    {
        var currency = rawCurrency?.Trim().ToUpperInvariant();
        var storable = currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper) ? currency : UnknownCurrency;
        var id = StaffPayoutIds.For(tenantId, kind, sourceId, storable);
        if (await payouts.Get(tenantId, id, ct) is not null)
        {
            return;
        }

        var invalid = !SupportedCurrencies.IsSupported(storable) ? FinanceErrors.UnsupportedCurrency
            : rawAmount <= 0 || rawAmount >= MaxStorable || decimal.Round(rawAmount, 2) != rawAmount ? FinanceErrors.InvalidAmount
            : null;
        var amount = Money.Of(Math.Abs(rawAmount) < MaxStorable ? decimal.Round(rawAmount, 2) : 0m, storable);
        var now = clock.UtcNow;
        payouts.Add(invalid is null
            ? new StaffPayout(tenantId, id, kind, sourceId, amount, audit, occurredAt, now, StaffPayoutStatus.Pending)
            : new StaffPayout(tenantId, id, kind, sourceId, amount, audit, occurredAt, now, StaffPayoutStatus.Rejected, ErrorCode: invalid.Code, ResolvedAt: now));
    }
}

/// <summary>Ödenen bordro (PayrollPaidV1): para birimi başına net toplam için bekleyen ödeme kaydı yazar. Inbox idempotent.</summary>
public sealed class PayrollPaidConsumer(StaffPayoutRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<PayrollPaidV1>
{
    private const string HandlerName = nameof(PayrollPaidConsumer);

    public async Task Handle(PayrollPaidV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        foreach (var total in e.Totals ?? [])
        {
            if (total.Net != 0)
            {
                await recorder.Record(e.TenantId, StaffPayoutKind.Payroll, e.RunId, total.Currency, total.Net, e.Audit, e.OccurredAt, ct);
            }
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}

/// <summary>Onaylı personel avansı (StaffAdvanceApprovedV1): avans nakdi için bekleyen ödeme kaydı yazar. Inbox idempotent.</summary>
public sealed class StaffAdvanceApprovedConsumer(StaffPayoutRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<StaffAdvanceApprovedV1>
{
    private const string HandlerName = nameof(StaffAdvanceApprovedConsumer);

    public async Task Handle(StaffAdvanceApprovedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        await recorder.Record(e.TenantId, StaffPayoutKind.Advance, e.AdvanceId, e.Currency, e.Amount, e.Audit, e.OccurredAt, ct);
        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}

/// <summary>
/// Onaylanan el ödemesi (HandpayApprovedV1): net tutar için bekleyen kasa ödemesi yazar (Kind Handpay). Kasiyer <see cref="ApplyStaffPayoutHandler"/> ile
/// açık vardiyasından nakit öder. Inbox idempotent; bozuk tutar/para birimi kalıcı "Rejected" olur.
/// </summary>
public sealed class HandpayApprovedConsumer(StaffPayoutRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<HandpayApprovedV1>
{
    private const string HandlerName = nameof(HandpayApprovedConsumer);

    public async Task Handle(HandpayApprovedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        await recorder.Record(e.TenantId, StaffPayoutKind.Handpay, e.HandpayId, e.Currency, e.NetAmount, e.Audit, e.OccurredAt, ct);
        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}

/// <summary>
/// Kasada bozdurulmak istenen TITO bileti (TitoRedemptionRequestedV1): bilet bedeli için bekleyen kasa ödemesi yazar (Kind Tito). Kasiyer
/// <see cref="ApplyStaffPayoutHandler"/> ile açık vardiyasından nakit öder. Inbox idempotent; kimlik (tenant, tür, bilet, para birimi) deterministiktir.
/// </summary>
public sealed class TitoRedemptionRequestedConsumer(StaffPayoutRecorder recorder, IFinanceInbox inbox, IFinanceUnitOfWork unitOfWork) : IIntegrationEventHandler<TitoRedemptionRequestedV1>
{
    private const string HandlerName = nameof(TitoRedemptionRequestedConsumer);

    public async Task Handle(TitoRedemptionRequestedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        await recorder.Record(e.TenantId, StaffPayoutKind.Tito, e.TicketId, e.Currency, e.Amount, e.Audit, e.OccurredAt, ct);
        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}

/// <summary>Bekleyen personel ödemesini uygular. Method Cash: komutu veren kasiyerin açık vardiyası + çekmece yeterli olmalı. Method Bank: vardiya verilmez.</summary>
/// <param name="Scope">Yalnız o kapsamın türleri uygulanır (personel / el ödemesi / TITO; ekranların yetkisi karışmaz); el ödemesi ve TITO yalnız Cash.</param>
public sealed record ApplyStaffPayoutCommand(TenantId TenantId, Guid PayoutId, string Method, Guid? ShiftId, AuditContext Audit, StaffPayoutScope Scope = StaffPayoutScope.Staff);

public sealed class ApplyStaffPayoutHandler(IStaffPayoutRepository payouts, IShiftRepository shifts, IFinanceUnitOfWork unitOfWork, IClock clock) : ICommandHandler<ApplyStaffPayoutCommand>
{
    public async Task<Result> Handle(ApplyStaffPayoutCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.TryParse<StaffPayoutMethod>(command.Method, true, out var method) || !Enum.IsDefined(method))
        {
            return FinanceErrors.StaffPayoutBadMethod;
        }

        await payouts.LockForApply(command.TenantId, command.PayoutId, ct);
        var payout = await payouts.Get(command.TenantId, command.PayoutId, ct);
        if (payout is null)
        {
            return FinanceErrors.StaffPayoutNotFound;
        }

        if (StaffPayoutKinds.ScopeOf(payout.Kind) != command.Scope)
        {
            return FinanceErrors.StaffPayoutNotFound;
        }

        if (StaffPayoutKinds.CashOnly(payout.Kind) && method != StaffPayoutMethod.Cash)
        {
            return FinanceErrors.StaffPayoutBadMethod;
        }

        if (payout.Status == StaffPayoutStatus.Applied && payout.Method == method && payout.ShiftId == command.ShiftId)
        {
            return Result.Success(); // aynı isteğin tekrarı: saklanan sonuç
        }

        if (payout.Status != StaffPayoutStatus.Pending)
        {
            return FinanceErrors.StaffPayoutNotPending;
        }

        var now = clock.UtcNow;
        if (method == StaffPayoutMethod.Bank)
        {
            if (command.ShiftId is not null)
            {
                return FinanceErrors.StaffPayoutNeedsShift;
            }

            await payouts.MarkApplied(payout, method, null, command.Audit, now, ct);
            await unitOfWork.Commit(ct);
            return Result.Success();
        }

        if (command.ShiftId is not { } shiftId)
        {
            return FinanceErrors.StaffPayoutNeedsShift;
        }

        var shift = await shifts.Get(command.TenantId, shiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var paid = shift.PayStaff(payout.Id, payout.Amount, command.Audit, now);
        if (paid.IsFailure)
        {
            return paid.Error;
        }

        await payouts.MarkApplied(payout, method, shift.Id, command.Audit, now, ct);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListStaffPayoutsQuery(TenantId TenantId, StaffPayoutStatus? Status, string? Cursor, int Limit, StaffPayoutScope Scope = StaffPayoutScope.Staff);

public sealed record StaffPayoutPage(IReadOnlyList<StaffPayoutView> Items, string? NextCursor);

public sealed class ListStaffPayoutsHandler(IStaffPayoutQuery query) : IQueryHandler<ListStaffPayoutsQuery, StaffPayoutPage>
{
    public const int MaxLimit = 100;

    public async Task<StaffPayoutPage> Handle(ListStaffPayoutsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var parts = request.Cursor?.Split('.', 2);
        DateTimeOffset? before = null;
        Guid? beforeId = null;
        if (parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id))
        {
            before = new DateTimeOffset(ticks, TimeSpan.Zero);
            beforeId = id;
        }

        var rows = await query.List(request.TenantId, new StaffPayoutFilter(request.Status, before, beforeId, limit + 1, request.Scope), ct);
        var items = rows.Take(limit).ToList();
        return new StaffPayoutPage(items, rows.Count > limit ? $"{items[^1].ReceivedAt.UtcTicks}.{items[^1].Id}" : null);
    }
}
