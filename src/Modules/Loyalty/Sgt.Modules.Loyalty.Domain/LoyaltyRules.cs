using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Domain;

/// <summary>
/// Tesisin kural seti (Spec 025): kazanım oranı, harcama sınırları, kademe eşikleri, son kullanma. Değişmez değer nesnesi;
/// değişiklik <see cref="LoyaltyRulesProposal"/> ile ve yeni sürüm olarak yapılır.
/// </summary>
public sealed record LoyaltyRules
{
    public const decimal DefaultTryPerPoint = 100m;
    public const long DefaultMinRedeem = 1;
    public const long DefaultMaxRedeem = 100_000;
    public const int MaxExpiryMonths = 120;

    private LoyaltyRules(int version, decimal tryPerPoint, long minRedeem, long maxRedeem, TierThresholds tiers, int expiryMonths)
    {
        Version = version;
        TryPerPoint = tryPerPoint;
        MinRedeemPoints = minRedeem;
        MaxRedeemPoints = maxRedeem;
        Tiers = tiers;
        ExpiryMonths = expiryMonths;
    }

    /// <summary>0 = tesiste hiç kural seti onaylanmamış, varsayılanlar geçerli.</summary>
    public int Version { get; }

    public decimal TryPerPoint { get; }

    public long MinRedeemPoints { get; }

    public long MaxRedeemPoints { get; }

    public TierThresholds Tiers { get; }

    /// <summary>0 = puan sona ermez.</summary>
    public int ExpiryMonths { get; }

    public static LoyaltyRules Default { get; } = new(0, DefaultTryPerPoint, DefaultMinRedeem, DefaultMaxRedeem, TierThresholds.Default, 0);

    public static Result<LoyaltyRules> Create(decimal tryPerPoint, long minRedeem, long maxRedeem, TierThresholds tiers, int expiryMonths) =>
        tryPerPoint > 0 && decimal.Round(tryPerPoint, 2) == tryPerPoint
        && minRedeem >= 1 && minRedeem <= maxRedeem
        && tiers is { IsValid: true }
        && expiryMonths is >= 0 and <= MaxExpiryMonths
            ? new LoyaltyRules(0, tryPerPoint, minRedeem, maxRedeem, tiers, expiryMonths)
            : LoyaltyErrors.InvalidRuleSet;

    public static LoyaltyRules Restore(int version, decimal tryPerPoint, long minRedeem, long maxRedeem, TierThresholds tiers, int expiryMonths) =>
        new(version, tryPerPoint, minRedeem, maxRedeem, tiers, expiryMonths);

    /// <summary>Aynı içerik (sürüm hariç).</summary>
    public bool SameContent(LoyaltyRules other) =>
        other is not null && TryPerPoint == other.TryPerPoint && MinRedeemPoints == other.MinRedeemPoints && MaxRedeemPoints == other.MaxRedeemPoints
        && Tiers == other.Tiers && ExpiryMonths == other.ExpiryMonths;

    public LoyaltyRules WithVersion(int version) => new(version, TryPerPoint, MinRedeemPoints, MaxRedeemPoints, Tiers, ExpiryMonths);

    /// <summary>Aşağı yuvarlama: teorik kazanç / oran (Spec 008 KK1).</summary>
    public long PointsFor(decimal theoreticalWinTry) =>
        theoreticalWinTry <= 0 ? 0 : (long)decimal.Floor(theoreticalWinTry / TryPerPoint);

    public Result CheckRedeem(long points) =>
        points >= MinRedeemPoints && points <= MaxRedeemPoints ? Result.Success() : LoyaltyErrors.RedeemOutOfBounds;

    /// <summary>Olay/denetim için okunur özet: sürüm ve oran.</summary>
    public string EarningBasis => $"kural v{Version}: {TryPerPoint} TRY = 1 puan";

    public string Describe() =>
        $"v{Version}: {TryPerPoint} TRY=1 puan, harcama {MinRedeemPoints}-{MaxRedeemPoints}, kademe {Tiers.Silver}/{Tiers.Gold}/{Tiers.Platinum}, süre {ExpiryMonths} ay";
}

/// <summary>Kural seti değişiklik önerisi; başka biri onaylayınca yeni sürüm olur (Spec 025 KK1–KK2).</summary>
public sealed class LoyaltyRulesProposal
{
    private readonly List<LoyaltyChange> _pending = [];

    private LoyaltyRulesProposal(Guid id, TenantId tenantId, LoyaltyRules proposed, int baseVersion, DateTimeOffset requestedAt, FourEyesDecision decision)
    {
        Id = id;
        TenantId = tenantId;
        Proposed = proposed;
        BaseVersion = baseVersion;
        RequestedAt = requestedAt;
        Decision = decision;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public LoyaltyRules Proposed { get; }

    /// <summary>Önerinin dayandığı (öneri anında geçerli) sürüm.</summary>
    public int BaseVersion { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public IReadOnlyList<LoyaltyChange> PendingChanges => _pending;

    public static Result<LoyaltyRulesProposal> Create(Guid id, TenantId tenantId, LoyaltyRules proposed, LoyaltyRules current, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(audit);
        var proposal = new LoyaltyRulesProposal(id, tenantId, proposed, current.Version, at, FourEyesDecision.Request(audit.Actor));
        proposal._pending.Add(new LoyaltyChange(Guid.NewGuid(), Guid.Empty, LoyaltyChangeKind.RuleSetProposed, Before(current, proposed), audit, at));
        return proposal;
    }

    public static LoyaltyRulesProposal Restore(Guid id, TenantId tenantId, LoyaltyRules proposed, int baseVersion, DateTimeOffset requestedAt, FourEyesDecision decision) =>
        new(id, tenantId, proposed, baseVersion, requestedAt, decision);

    /// <summary>Onayda öneri, verildiği sürüm hâlâ geçerliyse kabul edilir; red her zaman mümkündür.</summary>
    public Result Decide(LoyaltyRules current, bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(audit);
        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (approve && current.Version != BaseVersion)
        {
            return LoyaltyErrors.RuleProposalStale;
        }

        Decision.Decide(audit.Actor, approve, at);
        _pending.Add(new LoyaltyChange(
            Guid.NewGuid(), Guid.Empty, approve ? LoyaltyChangeKind.RuleSetApproved : LoyaltyChangeKind.RuleSetRejected, Before(current, Proposed), audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();

    private static string Before(LoyaltyRules before, LoyaltyRules after) => $"önce {before.Describe()} | sonra {after.Describe()}";
}

/// <summary>Son kullanma işinin deterministik anahtarı: tenant + iş günü (Spec 025 KK7).</summary>
public static class ExpiryRun
{
    public static Guid IdFor(TenantId tenantId, DateOnly day)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"loyalty.expiry:{tenantId.Value:N}:{day:yyyyMMdd}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}
