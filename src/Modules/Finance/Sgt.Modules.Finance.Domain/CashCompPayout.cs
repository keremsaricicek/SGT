using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum CashCompPayoutStatus
{
    Pending,
    AwaitingApproval,
    Paid,
}

public enum CashCompChangeKind
{
    ApprovalRequested,
    Rejected,
    Paid,
}

/// <summary>Denetime düşecek nakit comp ödeme adımı.</summary>
public sealed record CashCompChange(Guid Id, CashCompChangeKind Kind, Guid ShiftId, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>
/// Loyalty'nin onayladığı nakit/cashback comp'un Finance'teki ödeme kaydı (Spec 022 KK5, Spec 019 KK1).
/// Kimliği comp kimliğidir (tekrar tüketim aynı kaydı üretir). Değer alanları değişmez; yalnız durum ve ödeme/karar alanları ilerler:
/// Pending → (AwaitingApproval) → Paid. Eşik altında kasiyer tek başına öder; eşik ve üstünde ikinci kişi onaylar (reddedilirse Pending'e döner).
/// Fiilî çıkış çekmece defterine yazılır (<see cref="CashierShift.PayCashComp"/>).
/// </summary>
public sealed class CashCompPayout
{
    private readonly List<CashCompChange> _pending = [];

    private CashCompPayout(
        TenantId tenantId, Guid compId, Guid playerId, string kind, Money amount, decimal tryRate, decimal tryAmount, Guid? approvedBy,
        AuditContext audit, DateTimeOffset grantedAt, DateTimeOffset receivedAt)
    {
        TenantId = tenantId;
        CompId = compId;
        PlayerId = playerId;
        Kind = kind;
        Amount = amount;
        TryRate = tryRate;
        TryAmount = tryAmount;
        ApprovedBy = approvedBy;
        Audit = audit;
        GrantedAt = grantedAt;
        ReceivedAt = receivedAt;
    }

    public TenantId TenantId { get; }

    public Guid CompId { get; }

    public Guid PlayerId { get; }

    /// <summary>Cashback veya Cash.</summary>
    public string Kind { get; }

    public Money Amount { get; }

    public decimal TryRate { get; }

    public decimal TryAmount { get; }

    public Guid? ApprovedBy { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset GrantedAt { get; }

    public DateTimeOffset ReceivedAt { get; }

    public CashCompPayoutStatus Status { get; private set; }

    /// <summary>Ödeme isteğinin (veya eşik altında doğrudan ödemenin) vardiyası.</summary>
    public Guid? ShiftId { get; private set; }

    public AuditContext? RequestAudit { get; private set; }

    public DateTimeOffset? RequestedAt { get; private set; }

    /// <summary>Ödemeyi tamamlayan: doğrudan ödemede isteyen, onaylı ödemede onaylayan.</summary>
    public AuditContext? PaidAudit { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public Guid? PaidTransactionId { get; private set; }

    public IReadOnlyList<CashCompChange> PendingChanges => _pending;

    public void ClearPendingChanges() => _pending.Clear();

    /// <summary>İsteyen kasiyerin işlemi mi (günlük limit sayımı için).</summary>
    public UserId? PayerOfRecord => RequestAudit?.Actor;

    /// <summary>Tutar tavanı ve kasiyer günlük limitini denetler (istekte ve onayda yeniden).</summary>
    public Result CheckLimits(CompPayoutPolicy policy, decimal paidTodayTry)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.IsAboveCeiling(Amount.Currency, Amount.Amount))
        {
            return FinanceErrors.AmountAboveCeiling;
        }

        return policy.ExceedsDailyLimit(paidTodayTry, TryAmount) ? FinanceErrors.DailyPayoutLimit : Result.Success();
    }

    public bool NeedsSecondApproval(CompPayoutPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return policy.RequiresSecondApproval(TryAmount);
    }

    /// <summary>Eşik üstü ödeme için ikinci kişinin onayını ister (yalnız Pending'den).</summary>
    public Result RequestApproval(Guid shiftId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != CashCompPayoutStatus.Pending)
        {
            return FinanceErrors.CashCompNotPayable;
        }

        Status = CashCompPayoutStatus.AwaitingApproval;
        ShiftId = shiftId;
        RequestAudit = audit;
        RequestedAt = at;
        _pending.Add(new CashCompChange(Guid.NewGuid(), CashCompChangeKind.ApprovalRequested, shiftId, audit, at));
        return Result.Success();
    }

    /// <summary>
    /// Ödemeyi tamamlar. Pending'den doğrudan ödeme yalnız onay gerekmiyorsa; AwaitingApproval'dan ödeme istekteki vardiyada ve
    /// isteyenden farklı kişiyle (dört göz) olur.
    /// </summary>
    public Result MarkPaid(CompPayoutPolicy policy, Guid shiftId, Guid transactionId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        switch (Status)
        {
            case CashCompPayoutStatus.Pending:
                if (NeedsSecondApproval(policy))
                {
                    return FinanceErrors.CashCompNeedsApproval;
                }

                RequestAudit = audit;
                RequestedAt = at;
                break;
            case CashCompPayoutStatus.AwaitingApproval:
                if (ShiftId != shiftId)
                {
                    return FinanceErrors.CashCompShiftMismatch;
                }

                if (RequestAudit!.Actor == audit.Actor)
                {
                    return FourEyesDecision.SameUser;
                }

                break;
            default:
                return FinanceErrors.CashCompNotPayable;
        }

        Status = CashCompPayoutStatus.Paid;
        ShiftId = shiftId;
        PaidAudit = audit;
        PaidAt = at;
        PaidTransactionId = transactionId;
        _pending.Add(new CashCompChange(Guid.NewGuid(), CashCompChangeKind.Paid, shiftId, audit, at));
        return Result.Success();
    }

    /// <summary>Onay bekleyen ödemeyi reddeder; kayıt Pending'e döner (ödenmemiş yükümlülük sürer). İsteyen reddedemez.</summary>
    public Result RejectApproval(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status != CashCompPayoutStatus.AwaitingApproval)
        {
            return FinanceErrors.CashCompNotAwaiting;
        }

        if (RequestAudit!.Actor == audit.Actor)
        {
            return FourEyesDecision.SameUser;
        }

        var shiftId = ShiftId!.Value;
        Status = CashCompPayoutStatus.Pending;
        ShiftId = null;
        RequestAudit = null;
        RequestedAt = null;
        _pending.Add(new CashCompChange(Guid.NewGuid(), CashCompChangeKind.Rejected, shiftId, audit, at));
        return Result.Success();
    }

    public static Result<CashCompPayout> Receive(
        TenantId tenantId, Guid compId, Guid playerId, string kind, decimal amount, string currency, decimal tryRate, decimal tryAmount,
        Guid? approvedBy, AuditContext audit, DateTimeOffset grantedAt, DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return FinanceErrors.UnsupportedCurrency;
        }

        if (kind is not ("Cashback" or "Cash") || amount <= 0 || decimal.Round(amount, 2) != amount || tryRate <= 0 || tryAmount <= 0)
        {
            return FinanceErrors.InvalidAmount;
        }

        // TRY karşılığı eşik ve günlük limit kararlarının tabanıdır: olaydaki değere körü körüne güvenilmez (Finans denetimi F2).
        if (decimal.Round(amount * tryRate, 2, MidpointRounding.AwayFromZero) != tryAmount || (string.Equals(currency.Trim(), "TRY", StringComparison.OrdinalIgnoreCase) && (tryRate != 1m || tryAmount != amount)))
        {
            return FinanceErrors.TryAmountMismatch;
        }

        return new CashCompPayout(tenantId, compId, playerId, kind, Money.Of(amount, currency), tryRate, tryAmount, approvedBy, audit, grantedAt, receivedAt);
    }

    public static CashCompPayout Restore(
        TenantId tenantId, Guid compId, Guid playerId, string kind, Money amount, decimal tryRate, decimal tryAmount, Guid? approvedBy,
        AuditContext audit, DateTimeOffset grantedAt, DateTimeOffset receivedAt, CashCompPayoutStatus status, Guid? shiftId,
        AuditContext? requestAudit, DateTimeOffset? requestedAt, AuditContext? paidAudit, DateTimeOffset? paidAt, Guid? paidTransactionId) =>
        new(tenantId, compId, playerId, kind, amount, tryRate, tryAmount, approvedBy, audit, grantedAt, receivedAt)
        {
            Status = status, ShiftId = shiftId, RequestAudit = requestAudit, RequestedAt = requestedAt, PaidAudit = paidAudit, PaidAt = paidAt,
            PaidTransactionId = paidTransactionId,
        };
}
