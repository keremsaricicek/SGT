using Sgt.BuildingBlocks;

namespace Sgt.Modules.Loyalty.Domain;

public enum PointsEntryKind
{
    Earned,
    Adjusted,
    Redeemed,
    Expired,
}

/// <summary>Silinmez puan hareketi. SourceId: rating, düzeltme isteği veya comp isteği.</summary>
/// <summary>RuleVersion: Earned kaydında kazanıldığı kural sürümü (düzeltme aynı sürümle hesaplanır); diğerlerinde null.</summary>
public sealed record PointsEntry(Guid Id, PointsEntryKind Kind, long Points, Guid SourceId, AuditContext Audit, DateTimeOffset At, int? RuleVersion = null);

public enum LoyaltyChangeKind
{
    PointsEarned,
    PointsAdjusted,
    PointsRedeemed,
    PointsExpired,
    AdjustmentRequested,
    CompRequested,
    RequestApproved,
    RequestRejected,
    RuleChanged,
    CompPolicyProposed,
    CompPolicyApproved,
    CompPolicyRejected,
    RuleSetProposed,
    RuleSetApproved,
    RuleSetRejected,
}

public sealed record LoyaltyChange(Guid Id, Guid PlayerId, LoyaltyChangeKind Kind, string Detail, AuditContext Audit, DateTimeOffset At);

/// <summary>Oyuncunun puan hesabı. Bakiye hareketlerin toplamıdır ve eksiye düşmez (Spec 008 KK3).</summary>
public sealed class LoyaltyAccount
{
    private readonly List<PointsEntry> _entries = [];
    private readonly List<LoyaltyChange> _pending = [];

    private LoyaltyAccount(TenantId tenantId, Guid playerId)
    {
        TenantId = tenantId;
        PlayerId = playerId;
    }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public IReadOnlyList<PointsEntry> Entries => _entries;

    public long Balance => _entries.Sum(e => e.Points);

    public long LifetimeEarned => _entries.Where(e => e.Kind == PointsEntryKind.Earned).Sum(e => e.Points);

    public Tier Tier => Tiers.For(LifetimeEarned);

    public Tier TierUnder(TierThresholds thresholds) => Tiers.For(LifetimeEarned, thresholds);

    public IReadOnlyList<LoyaltyChange> PendingChanges => _pending;

    public static LoyaltyAccount Open(TenantId tenantId, Guid playerId) => new(tenantId, playerId);

    public static LoyaltyAccount Restore(TenantId tenantId, Guid playerId, IEnumerable<PointsEntry> entries)
    {
        var account = new LoyaltyAccount(tenantId, playerId);
        account._entries.AddRange(entries);
        return account;
    }

    /// <summary>
    /// Rating puanını uygular; düzeltmede yalnızca fark kaydedilir (KK2). Puan harcanmışsa düşüş bakiyeyi
    /// sıfırın altına indirmez.
    /// </summary>
    public void EarnFromRating(Guid ratingId, long points, AuditContext audit, DateTimeOffset at, string? basis = null, int? ruleVersion = null)
    {
        var alreadyEarned = _entries.Where(e => e.Kind == PointsEntryKind.Earned && e.SourceId == ratingId).Sum(e => e.Points);
        var delta = Math.Max(points - alreadyEarned, -Balance);
        if (delta == 0)
        {
            return;
        }

        Add(PointsEntryKind.Earned, delta, ratingId, audit, at, LoyaltyChangeKind.PointsEarned, basis, ruleVersion);
    }

    /// <summary>Bu rating'in ilk kazanımındaki kural sürümü; rating daha önce puanlanmadıysa (veya eski kayıtta yoksa) null.</summary>
    public int? RuleVersionEarnedUnder(Guid ratingId) =>
        _entries.Where(e => e.Kind == PointsEntryKind.Earned && e.SourceId == ratingId).Select(e => e.RuleVersion).FirstOrDefault(v => v is not null);

    /// <summary>
    /// Süresi dolan puanı düşer (Spec 025 KK7). Kesitten önce kazanılan net puandan, harcanan ve önceden süresi dolanlar
    /// (en eski puandan düşülmüş sayılır) çıkarılır; bakiyeyi aşamaz. Aynı runId ikinci kez etkisizdir.
    /// Dönen değer düşülen puandır (0 = etki yok).
    /// </summary>
    public long ExpireBefore(Guid runId, DateTimeOffset cutoff, AuditContext audit, DateTimeOffset at, string basis)
    {
        if (_entries.Any(e => e.Kind == PointsEntryKind.Expired && e.SourceId == runId))
        {
            return 0;
        }

        var earnedBefore = _entries.Where(e => e.Kind == PointsEntryKind.Earned && e.At < cutoff).Sum(e => e.Points);
        var consumed = -_entries.Where(e => e.Kind is PointsEntryKind.Redeemed or PointsEntryKind.Expired).Sum(e => e.Points);
        var expirable = Math.Min(earnedBefore - consumed, Balance);
        if (expirable <= 0)
        {
            return 0;
        }

        Add(PointsEntryKind.Expired, -expirable, runId, audit, at, LoyaltyChangeKind.PointsExpired, basis);
        return expirable;
    }

    public Result Adjust(Guid requestId, long points, AuditContext audit, DateTimeOffset at)
    {
        if (points == 0)
        {
            return LoyaltyErrors.InvalidPoints;
        }

        if (Balance + points < 0)
        {
            return LoyaltyErrors.InsufficientPoints;
        }

        Add(PointsEntryKind.Adjusted, points, requestId, audit, at, LoyaltyChangeKind.PointsAdjusted);
        return Result.Success();
    }

    public Result Redeem(Guid compId, long points, AuditContext audit, DateTimeOffset at)
    {
        if (points <= 0)
        {
            return LoyaltyErrors.InvalidPoints;
        }

        if (Balance < points)
        {
            return LoyaltyErrors.InsufficientPoints;
        }

        Add(PointsEntryKind.Redeemed, -points, compId, audit, at, LoyaltyChangeKind.PointsRedeemed);
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();

    private void Add(PointsEntryKind kind, long points, Guid sourceId, AuditContext audit, DateTimeOffset at, LoyaltyChangeKind change, string? basis = null, int? ruleVersion = null)
    {
        _entries.Add(new PointsEntry(Guid.NewGuid(), kind, points, sourceId, audit, at, ruleVersion));
        _pending.Add(new LoyaltyChange(Guid.NewGuid(), PlayerId, change, basis is null ? $"{points} puan" : $"{points} puan ({basis})", audit, at));
    }
}
