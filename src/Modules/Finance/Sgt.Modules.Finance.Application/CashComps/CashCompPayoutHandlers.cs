using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.CashComps;

/// <summary>Nakit comp ödemesi: comp kimliği idempotency anahtarıdır (Spec 019 KK1). Note/serbest metin yoktur.</summary>
public sealed record PayCashCompCommand(TenantId TenantId, Guid CompId, Guid ShiftId, AuditContext Audit);

public sealed record DecideCashCompPayoutCommand(TenantId TenantId, Guid CompId, bool Approve, AuditContext Audit);

/// <summary>Ödeme sonucu: Paid veya AwaitingApproval. Tekrar istekte saklanan kayıttan kurulur.</summary>
public sealed record CashCompPayoutResult(Guid CompId, string Status, Guid? TransactionId, string Currency, decimal Amount, Guid? ShiftId)
{
    public static CashCompPayoutResult From(CashCompPayout p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return new(p.CompId, p.Status.ToString(), p.PaidTransactionId, p.Amount.Currency, p.Amount.Amount, p.ShiftId);
    }
}

/// <summary>Ödeme ve onay için ortak okumalar: kayıt, politika, oyuncu kısıtı ve limitler (istekte ve onayda yeniden okunur).</summary>
public sealed class CompPayoutGate(ICashCompPayoutRepository payouts, IPlayerStatusQuery players, ICompPayoutPolicyProvider policies, ICashCompPayoutQuery query, IClock clock)
{
    public sealed record Loaded(CashCompPayout Payout, CompPayoutPolicy Policy);

    public async Task<Result<Loaded>> Load(TenantId tenantId, Guid compId, CancellationToken ct)
    {
        var payout = await payouts.Get(tenantId, compId, ct);
        return payout is null ? FinanceErrors.CashCompNotFound : new Loaded(payout, await policies.Get(tenantId, ct));
    }

    /// <summary>Değer veren işlem: kısıtlı oyuncuya ödenmez; tavan ve kasiyer günlük limiti.</summary>
    public async Task<Result> CheckPayable(TenantId tenantId, Loaded loaded, UserId cashier, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        var player = await players.GetStatus(tenantId, loaded.Payout.PlayerId, ct);
        if (player is null)
        {
            return FinanceErrors.PlayerNotFound;
        }

        if (player.IsRestricted)
        {
            return FinanceErrors.PlayerRestricted;
        }

        var day = BusinessDay.For(clock.LocalToday());
        var paidToday = await query.PaidTotalTryBy(tenantId, cashier, day.Start, day.End, ct);
        return loaded.Payout.CheckLimits(loaded.Policy, paidToday);
    }
}

/// <summary>
/// Kasiyer, vardiyasındaki çekmeceden nakit comp öder (Spec 019 KK1). Eşik altında anında ödenir; eşik ve üstünde onay istenir.
/// </summary>
public sealed class PayCashCompHandler(CompPayoutGate gate, IShiftRepository shifts, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<PayCashCompCommand, CashCompPayoutResult>
{
    public async Task<Result<CashCompPayoutResult>> Handle(PayCashCompCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await gate.Load(command.TenantId, command.CompId, ct);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (payout, policy) = (loaded.Value.Payout, loaded.Value.Policy);
        if (payout.Status != CashCompPayoutStatus.Pending)
        {
            // Aynı istek (aynı kasiyer ve vardiya) tekrarı saklanan sonucu döner; başkasının isteği çakışmadır.
            return payout.RequestAudit?.Actor == command.Audit.Actor && payout.ShiftId == command.ShiftId
                ? CashCompPayoutResult.From(payout)
                : FinanceErrors.CashCompNotPayable;
        }

        var payable = await gate.CheckPayable(command.TenantId, loaded.Value, command.Audit.Actor, ct);
        if (payable.IsFailure)
        {
            return payable.Error;
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var allowed = shift.CanOperate(command.Audit);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var now = clock.UtcNow;
        if (payout.NeedsSecondApproval(policy))
        {
            var requested = payout.RequestApproval(command.ShiftId, command.Audit, now);
            if (requested.IsFailure)
            {
                return requested.Error;
            }
        }
        else
        {
            var transactionId = Guid.NewGuid();
            var paid = shift.PayCashComp(transactionId, payout.PlayerId, payout.Amount, ownerPays: true, command.Audit, now);
            if (paid.IsFailure)
            {
                return paid.Error;
            }

            var marked = payout.MarkPaid(policy, command.ShiftId, transactionId, command.Audit, now);
            if (marked.IsFailure)
            {
                return marked.Error;
            }
        }

        await unitOfWork.Commit(ct);
        return CashCompPayoutResult.From(payout);
    }
}

/// <summary>
/// İkinci kişi onay bekleyen ödemeyi onaylar (çekmeceden ödenir) veya reddeder (Pending'e döner). İsteyen karar veremez;
/// onayda oyuncu kısıtı, limitler, vardiya ve çekmece bakiyesi yeniden okunur.
/// </summary>
public sealed class DecideCashCompPayoutHandler(CompPayoutGate gate, IShiftRepository shifts, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideCashCompPayoutCommand>
{
    public async Task<Result> Handle(DecideCashCompPayoutCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await gate.Load(command.TenantId, command.CompId, ct);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (payout, policy) = (loaded.Value.Payout, loaded.Value.Policy);
        if (command.Approve && payout.Status == CashCompPayoutStatus.Paid && payout.PaidAudit?.Actor == command.Audit.Actor)
        {
            return Result.Success(); // aynı onayın tekrarı (ağ yeniden denemesi): saklanan sonuç, ikinci ödeme yok
        }

        if (payout.Status != CashCompPayoutStatus.AwaitingApproval)
        {
            return FinanceErrors.CashCompNotAwaiting;
        }

        if (payout.RequestAudit!.Actor == command.Audit.Actor)
        {
            return FourEyesDecision.SameUser;
        }

        var now = clock.UtcNow;
        if (!command.Approve)
        {
            var rejected = payout.RejectApproval(command.Audit, now);
            if (rejected.IsFailure)
            {
                return rejected;
            }

            await unitOfWork.Commit(ct);
            return Result.Success();
        }

        var payable = await gate.CheckPayable(command.TenantId, loaded.Value, payout.RequestAudit.Actor, ct);
        if (payable.IsFailure)
        {
            return payable;
        }

        var shift = await shifts.Get(command.TenantId, payout.ShiftId!.Value, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var transactionId = Guid.NewGuid();
        var paid = shift.PayCashComp(transactionId, payout.PlayerId, payout.Amount, ownerPays: false, command.Audit, now);
        if (paid.IsFailure)
        {
            return paid.Error;
        }

        var marked = payout.MarkPaid(policy, shift.Id, transactionId, command.Audit, now);
        if (marked.IsFailure)
        {
            return marked;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>İmleç: (GrantedAt, CompId) çiftinden önceki kayıtlar; "ticks.guid".</summary>
public sealed record ListCashCompPayoutsQuery(TenantId TenantId, CashCompPayoutStatus? Status, string? Cursor, int Limit);

public sealed record CashCompPayoutPage(IReadOnlyList<CashCompPayoutView> Items, string? NextCursor);

public sealed class ListCashCompPayoutsHandler(ICashCompPayoutQuery query) : IQueryHandler<ListCashCompPayoutsQuery, CashCompPayoutPage>
{
    public const int MaxLimit = 100;

    public async Task<CashCompPayoutPage> Handle(ListCashCompPayoutsQuery request, CancellationToken ct)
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

        var rows = await query.List(request.TenantId, new CashCompPayoutFilter(request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].GrantedAt.UtcTicks}.{items[^1].CompId}" : null;
        return new CashCompPayoutPage(items, next);
    }
}
