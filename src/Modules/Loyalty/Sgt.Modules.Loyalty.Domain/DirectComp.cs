using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Domain;

public enum CompKind
{
    Food,
    Room,
    Transport,
    Cashback,
    Cash,
}

public enum DirectCompStatus
{
    Granted,
    Pending,
    Approved,
    Rejected,
}

public enum DirectCompChangeKind
{
    Granted,
    PendingApproval,
    Approved,
    Rejected,
}

public sealed record DirectCompChange(Guid Id, DirectCompChangeKind Kind, AuditContext Audit, DateTimeOffset At);

/// <summary>Tesis ayarı: tek işlem tavanı, onay eşiği, kullanıcı başına günlük toplam (TRY). Spec 022 KK1–KK2, KK9.</summary>
public sealed record CompPolicy
{
    public const decimal DefaultMaxPerComp = 5_000m;
    public const decimal DefaultApprovalThreshold = 1_000m;
    public const decimal DefaultDailyUserLimit = 10_000m;

    private CompPolicy(decimal maxPerComp, decimal approvalThreshold, decimal dailyUserLimit)
    {
        MaxPerComp = maxPerComp;
        ApprovalThreshold = approvalThreshold;
        DailyUserLimit = dailyUserLimit;
    }

    public decimal MaxPerComp { get; }

    public decimal ApprovalThreshold { get; }

    public decimal DailyUserLimit { get; }

    public static CompPolicy Default { get; } = new(DefaultMaxPerComp, DefaultApprovalThreshold, DefaultDailyUserLimit);

    public static Result<CompPolicy> Create(decimal maxPerComp, decimal approvalThreshold, decimal dailyUserLimit) =>
        approvalThreshold > 0 && approvalThreshold <= maxPerComp && maxPerComp <= dailyUserLimit
        && decimal.Round(maxPerComp, 2) == maxPerComp && decimal.Round(approvalThreshold, 2) == approvalThreshold && decimal.Round(dailyUserLimit, 2) == dailyUserLimit
            ? new CompPolicy(maxPerComp, approvalThreshold, dailyUserLimit)
            : LoyaltyErrors.InvalidCompPolicy;

    public static CompPolicy Restore(decimal maxPerComp, decimal approvalThreshold, decimal dailyUserLimit) => new(maxPerComp, approvalThreshold, dailyUserLimit);
}

/// <summary>
/// Doğrudan comp (Spec 022). Eşik altı hemen Granted; eşik üstü Pending ve dört göz. Cashback ve Nakit Finance'e olay üretir.
/// </summary>
public sealed class DirectComp
{
    private readonly List<DirectCompChange> _pending = [];

    private DirectComp(
        Guid id, TenantId tenantId, Guid playerId, CompKind kind, Money amount, decimal tryRate, decimal tryAmount, string description,
        DateTimeOffset requestedAt, UserId requestedBy, DirectCompStatus status, FourEyesDecision? decision)
    {
        Id = id;
        TenantId = tenantId;
        PlayerId = playerId;
        Kind = kind;
        Amount = amount;
        TryRate = tryRate;
        TryAmount = tryAmount;
        Description = description;
        RequestedAt = requestedAt;
        RequestedBy = requestedBy;
        Status = status;
        Decision = decision;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public CompKind Kind { get; }

    public Money Amount { get; }

    /// <summary>Kullanılan kur (1 birim para = kaç TRY); TRY için 1. Onayda yeniden okunur.</summary>
    public decimal TryRate { get; private set; }

    public decimal TryAmount { get; private set; }

    public string Description { get; }

    public DateTimeOffset RequestedAt { get; }

    public UserId RequestedBy { get; }

    public DirectCompStatus Status { get; private set; }

    public FourEyesDecision? Decision { get; }

    public bool IsEffective => Status is DirectCompStatus.Granted or DirectCompStatus.Approved;

    public bool IsCash => Kind is CompKind.Cashback or CompKind.Cash;

    public IReadOnlyList<DirectCompChange> PendingChanges => _pending;

    /// <summary>TRY karşılığı: açık yuvarlama (2 hane, sıfırdan uzağa).</summary>
    public static decimal ToTry(decimal amount, decimal rate) => decimal.Round(amount * rate, 2, MidpointRounding.AwayFromZero);

    public static Result<DirectComp> Create(
        Guid id, TenantId tenantId, Guid playerId, CompKind kind, Money amount, decimal tryRate, string description,
        CompPolicy policy, decimal givenTodayTry, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        var valid = ValidateAmount(amount);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            return LoyaltyErrors.DescriptionRequired;
        }

        if (tryRate <= 0)
        {
            return LoyaltyErrors.RateMissing;
        }

        var tryAmount = ToTry(amount.Amount, tryRate);
        var limits = CheckLimits(tryAmount, policy, givenTodayTry);
        if (limits.IsFailure)
        {
            return limits.Error;
        }

        var needsApproval = tryAmount > policy.ApprovalThreshold;
        var comp = new DirectComp(
            id, tenantId, playerId, kind, amount, tryRate, tryAmount, description.Trim(), at, audit.Actor,
            needsApproval ? DirectCompStatus.Pending : DirectCompStatus.Granted,
            needsApproval ? FourEyesDecision.Request(audit.Actor) : null);
        comp._pending.Add(new DirectCompChange(Guid.NewGuid(), needsApproval ? DirectCompChangeKind.PendingApproval : DirectCompChangeKind.Granted, audit, at));
        return comp;
    }

    public static DirectComp Restore(
        Guid id, TenantId tenantId, Guid playerId, CompKind kind, Money amount, decimal tryRate, decimal tryAmount, string description,
        DateTimeOffset requestedAt, UserId requestedBy, DirectCompStatus status, FourEyesDecision? decision) =>
        new(id, tenantId, playerId, kind, amount, tryRate, tryAmount, description, requestedAt, requestedBy, status, decision);

    /// <summary>
    /// Pending comp'u onaylar/reddeder. Onayda yeni kur, tavan ve günlük toplam yeniden doğrulanır (kısıt kontrolü çağıranda).
    /// Red her zaman mümkündür.
    /// </summary>
    public Result Decide(bool approve, decimal tryRate, CompPolicy policy, decimal givenTodayTry, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(audit);
        if (Decision is null || Status != DirectCompStatus.Pending)
        {
            return LoyaltyErrors.AlreadyDecided;
        }

        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var newTry = TryAmount;
        if (approve)
        {
            if (tryRate <= 0)
            {
                return LoyaltyErrors.RateMissing;
            }

            newTry = ToTry(Amount.Amount, tryRate);
            var limits = CheckLimits(newTry, policy, givenTodayTry);
            if (limits.IsFailure)
            {
                return limits;
            }
        }

        Decision.Decide(audit.Actor, approve, at);
        if (approve)
        {
            TryRate = tryRate;
            TryAmount = newTry;
        }

        Status = approve ? DirectCompStatus.Approved : DirectCompStatus.Rejected;
        _pending.Add(new DirectCompChange(Guid.NewGuid(), approve ? DirectCompChangeKind.Approved : DirectCompChangeKind.Rejected, audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();

    private static Result ValidateAmount(Money amount)
    {
        if (!SupportedCurrencies.IsSupported(amount.Currency))
        {
            return LoyaltyErrors.UnsupportedCurrency;
        }

        return amount.Amount > 0 && decimal.Round(amount.Amount, 2) == amount.Amount ? Result.Success() : LoyaltyErrors.InvalidCompAmount;
    }

    private static Result CheckLimits(decimal tryAmount, CompPolicy policy, decimal givenTodayTry)
    {
        if (tryAmount > policy.MaxPerComp)
        {
            return LoyaltyErrors.CompAboveCeiling;
        }

        return givenTodayTry + tryAmount > policy.DailyUserLimit ? LoyaltyErrors.CompDailyLimitExceeded : Result.Success();
    }
}

/// <summary>Tesis ayarı değişiklik önerisi; başka biri onaylayınca geçerli olur (Spec 022 KK9).</summary>
public sealed class CompPolicyProposal
{
    private readonly List<LoyaltyChange> _pending = [];

    private CompPolicyProposal(Guid id, TenantId tenantId, CompPolicy proposed, DateTimeOffset requestedAt, FourEyesDecision decision)
    {
        Id = id;
        TenantId = tenantId;
        Proposed = proposed;
        RequestedAt = requestedAt;
        Decision = decision;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public CompPolicy Proposed { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public IReadOnlyList<LoyaltyChange> PendingChanges => _pending;

    public static Result<CompPolicyProposal> Create(
        Guid id, TenantId tenantId, decimal maxPerComp, decimal approvalThreshold, decimal dailyUserLimit, CompPolicy current, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(audit);
        var policy = CompPolicy.Create(maxPerComp, approvalThreshold, dailyUserLimit);
        if (policy.IsFailure)
        {
            return policy.Error;
        }

        var proposal = new CompPolicyProposal(id, tenantId, policy.Value, at, FourEyesDecision.Request(audit.Actor));
        proposal._pending.Add(new LoyaltyChange(Guid.NewGuid(), Guid.Empty, LoyaltyChangeKind.CompPolicyProposed, Describe(current, policy.Value), audit, at));
        return proposal;
    }

    public static CompPolicyProposal Restore(Guid id, TenantId tenantId, CompPolicy proposed, DateTimeOffset requestedAt, FourEyesDecision decision) =>
        new(id, tenantId, proposed, requestedAt, decision);

    /// <summary>Onaylanırsa true döner; çağıran yeni ayarı saklar.</summary>
    public Result Decide(CompPolicy current, bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(audit);
        var result = Decision.Decide(audit.Actor, approve, at);
        if (result.IsSuccess)
        {
            _pending.Add(new LoyaltyChange(
                Guid.NewGuid(), Guid.Empty, approve ? LoyaltyChangeKind.CompPolicyApproved : LoyaltyChangeKind.CompPolicyRejected, Describe(current, Proposed), audit, at));
        }

        return result;
    }

    public void ClearPendingChanges() => _pending.Clear();

    private static string Describe(CompPolicy before, CompPolicy after) =>
        $"tavan {before.MaxPerComp}→{after.MaxPerComp}, eşik {before.ApprovalThreshold}→{after.ApprovalThreshold}, günlük {before.DailyUserLimit}→{after.DailyUserLimit} TRY";
}
