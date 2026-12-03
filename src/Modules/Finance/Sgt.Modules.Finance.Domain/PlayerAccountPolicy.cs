using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Oyuncu hesabı politikası (tesis ayarı, Spec 017). Tavan: tek işlemde en çok tutar.
/// Discount tavanı: oyuncunun net kaybının yüzdesi (0–100); varsayılan %30.
/// El sonucu günlük uyarı eşiği: bir kullanıcının iş gününde girdiği kazanç toplamı bu tutara ulaşınca işlem işaretlenir (engellenmez).
/// El başına azami çarpan: |değişim| bahsin bu katını aşarsa işlem işaretlenir (engellenmez, ikinci onay YOKTUR: sahip kararı, yalnız uyarı).
/// </summary>
public sealed record PlayerAccountPolicy(
    IReadOnlyDictionary<string, decimal> SingleOperationCeiling, decimal DiscountCeilingPercent, IReadOnlyDictionary<string, decimal> HandWinDailyWarning,
    decimal MaxHandMultiple = PlayerAccountPolicy.DefaultMaxHandMultiple)
    : IValidatablePolicy
{
    public const decimal DefaultMaxHandMultiple = 50m;

    public static PlayerAccountPolicy Default { get; } = new(
        new Dictionary<string, decimal> { ["TRY"] = 5_000_000m, ["EUR"] = 150_000m, ["GBP"] = 150_000m, ["USD"] = 150_000m },
        30m,
        new Dictionary<string, decimal> { ["TRY"] = 10_000_000m, ["EUR"] = 300_000m, ["GBP"] = 300_000m, ["USD"] = 300_000m });

    public Result Validate()
    {
        if (DiscountCeilingPercent is < 0m or > 100m)
        {
            return FinanceErrors.InvalidSetting("Discount tavanı yüzdesi 0–100 arasında olmalıdır.");
        }

        if (MaxHandMultiple is <= 0m or > 1_000m || decimal.Round(MaxHandMultiple, 2) != MaxHandMultiple)
        {
            return FinanceErrors.InvalidSetting("El başına azami çarpan 0'dan büyük ve en çok 1000 olmalıdır (en çok 2 ondalık).");
        }

        var ceiling = PolicyChecks.Amounts(SingleOperationCeiling, "Tek işlem tavanı", allowZero: false);
        return ceiling.IsFailure ? ceiling : PolicyChecks.Amounts(HandWinDailyWarning, "El sonucu günlük uyarı eşiği", allowZero: false);
    }

    internal bool IsAboveCeiling(string currency, decimal amount) =>
        !SingleOperationCeiling.TryGetValue(currency, out var ceiling) || amount > ceiling;

    /// <summary>Kullanıcının günlük kazanç girişi toplamı eşiğe ulaştı mı; eşik tanımsızsa her kazanç işaretlenir (güvenli varsayılan).</summary>
    internal bool IsHandWinFlagged(string currency, decimal dailyTotal) =>
        !HandWinDailyWarning.TryGetValue(currency, out var threshold) || dailyTotal >= threshold;

    /// <summary>El değişimi bahse göre aşırı mı: bahis biliniyorsa |değişim| &gt; bahis x çarpan (bahis bilinmiyorsa kontrol yoktur).</summary>
    internal bool IsHandDeltaAboveBetMultiple(decimal? bet, decimal delta) =>
        bet is > 0m && Math.Abs(delta) > bet.Value * MaxHandMultiple;

    /// <summary>Net kaybın izin verilen en çok discount tutarı; açık aşağı yuvarlama.</summary>
    public decimal MaxDiscount(decimal netLoss) =>
        netLoss <= 0m || DiscountCeilingPercent is < 0m or > 100m
            ? 0m
            : decimal.Round(netLoss * DiscountCeilingPercent / 100m, 2, MidpointRounding.ToZero);
}

/// <summary>
/// El sonucu girişinin okunan bağlamı: masanın o para birimindeki chip stoğu ve girişi yapan kullanıcının iş gününde girdiği kazanç toplamı.
/// Dört göz yoktur (inspector el sonu tek dokunuş: sahip kararı); onun yerine masa stoğu kontrolü ve günlük toplam işaretlemesi vardır.
/// </summary>
public sealed record HandContext(decimal TableChips, decimal ActorWinsToday, decimal? Bet = null);
