namespace Sgt.Modules.Loyalty.Domain;

public enum Tier
{
    Bronze,
    Silver,
    Gold,
    Platinum,
}

/// <summary>Kademe eşikleri (toplam kazanılan puan): 0 &lt; Gümüş &lt; Altın &lt; Platin (Spec 025 KK3).</summary>
public sealed record TierThresholds(long Silver, long Gold, long Platinum)
{
    public static TierThresholds Default { get; } = new(1_000, 5_000, 20_000);

    public bool IsValid => Silver > 0 && Silver < Gold && Gold < Platinum;
}

/// <summary>Seviye: toplam kazanılan puana göre (Spec 008 KK4, Spec 025 KK6).</summary>
public static class Tiers
{
    public static Tier For(long lifetimeEarned) => For(lifetimeEarned, TierThresholds.Default);

    public static Tier For(long lifetimeEarned, TierThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (lifetimeEarned >= thresholds.Platinum)
        {
            return Tier.Platinum;
        }

        if (lifetimeEarned >= thresholds.Gold)
        {
            return Tier.Gold;
        }

        return lifetimeEarned >= thresholds.Silver ? Tier.Silver : Tier.Bronze;
    }
}
