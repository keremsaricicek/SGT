using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Domain;

public enum EntryDecision
{
    Allowed,
    AllowedWithWarning,
    Denied,
}

public enum EntryDenyReason
{
    UnknownCard,
    Restricted,
    Underage,
}

/// <summary>Giriş kararı; uyarılar izin verilse bile taşınır (Spec 023).</summary>
public sealed record EntryOutcome(EntryDecision Decision, EntryDenyReason? Reason, IReadOnlyList<string> Warnings)
{
    public static EntryOutcome Deny(EntryDenyReason reason) => new(EntryDecision.Denied, reason, []);
}

/// <summary>Giriş kuralları (saf iş kuralı): kısıt, yaş, uyarı (Spec 023 KK2–KK5).</summary>
public static class EntryPolicy
{
    public const int DefaultMinimumAge = 21;
    public const int LowestMinimumAge = 18;
    public const int HighestMinimumAge = 30;

    public static readonly Error MinimumAgeOutOfRange = new("Player.EntryAgeOutOfRange", $"Asgari giriş yaşı {LowestMinimumAge}-{HighestMinimumAge} arasında olmalıdır.");

    public static EntryOutcome Evaluate(Player? player, int minimumAge, DateOnly today, DateTimeOffset now)
    {
        if (player is null)
        {
            return EntryOutcome.Deny(EntryDenyReason.UnknownCard);
        }

        if (player.IsRestricted(now))
        {
            return EntryOutcome.Deny(EntryDenyReason.Restricted);
        }

        if (player.Details.BirthDate.AddYears(minimumAge) > today)
        {
            return EntryOutcome.Deny(EntryDenyReason.Underage);
        }

        return player.HasWarning(now)
            ? new EntryOutcome(EntryDecision.AllowedWithWarning, null, [nameof(RestrictionType.Blacklisted)])
            : new EntryOutcome(EntryDecision.Allowed, null, []);
    }
}
