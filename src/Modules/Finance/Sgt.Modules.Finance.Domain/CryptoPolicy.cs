using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Kripto alımı politikası (tesis ayarı, Spec 018): izinli ağlar, tek kayıt tavanı (karşılık tutarı), ağ başına referans (piyasa) kuru ve
/// istenen kurun referanstan en çok sapabileceği yüzde. Referans kur: 1 birim kriptonun TRY karşılığı; ağ için tanımlı değilse onay/istek reddedilir
/// (güvenli varsayılan). Varsayılan fiyatlar yer tutucudur; tesis ayarı yönetimi geldiğinde güncel fiyat kaynağıyla değiştirilir.
/// </summary>
public sealed record CryptoPolicy(
    IReadOnlySet<string> Networks,
    IReadOnlyDictionary<string, decimal> SingleOperationCeiling,
    IReadOnlyDictionary<string, decimal> ReferenceRatesTry,
    decimal MaxRateDeviationPercent)
    : IValidatablePolicy
{
    public static CryptoPolicy Default { get; } = new(
        new HashSet<string>(StringComparer.Ordinal) { "BTC", "ETH", "USDT-TRC20", "USDT-ERC20", "USDC-ERC20", "LTC" },
        new Dictionary<string, decimal> { ["TRY"] = 5_000_000m, ["EUR"] = 150_000m, ["GBP"] = 150_000m, ["USD"] = 150_000m },
        new Dictionary<string, decimal>
        {
            ["BTC"] = 3_000_000m, ["ETH"] = 120_000m, ["USDT-TRC20"] = 40m, ["USDT-ERC20"] = 40m, ["USDC-ERC20"] = 40m, ["LTC"] = 4_000m,
        },
        5m);

    public Result Validate()
    {
        if (Networks is null || Networks.Count == 0 || Networks.Any(n => string.IsNullOrWhiteSpace(n) || !string.Equals(n, n.Trim().ToUpperInvariant(), StringComparison.Ordinal)))
        {
            return FinanceErrors.InvalidSetting("En az bir kripto ağı gerekir; ağ kodları BÜYÜK HARF olmalıdır.");
        }

        if (MaxRateDeviationPercent is <= 0m or > 50m)
        {
            return FinanceErrors.InvalidSetting("Kur sapması yüzdesi 0'dan büyük ve en çok 50 olmalıdır.");
        }

        if (ReferenceRatesTry is null || Networks.Any(n => !ReferenceRatesTry.TryGetValue(n, out var rate) || rate <= 0m || rate > PolicyChecks.MaxAmount) || ReferenceRatesTry.Keys.Any(k => !Networks.Contains(k)))
        {
            return FinanceErrors.InvalidSetting("Her ağ için sıfırdan büyük bir referans kur gerekir; ağ dışı kur yazılamaz.");
        }

        return PolicyChecks.Amounts(SingleOperationCeiling, "Tek işlem tavanı", allowZero: false);
    }

    internal bool IsAboveCeiling(string currency, decimal amount) =>
        !SingleOperationCeiling.TryGetValue(currency, out var ceiling) || amount > ceiling;

    /// <summary>Ağın referans kuru (TRY); tanımlı değilse null.</summary>
    public decimal? ReferenceRateTry(string network) =>
        ReferenceRatesTry.TryGetValue(network, out var rate) && rate > 0m ? rate : null;

    /// <summary>İstenen kur referanstan en çok %<see cref="MaxRateDeviationPercent"/> sapabilir (iki yönde).</summary>
    public bool IsRateWithinTolerance(decimal rate, decimal reference) =>
        reference > 0m && MaxRateDeviationPercent >= 0m && Math.Abs(rate - reference) * 100m <= reference * MaxRateDeviationPercent;
}
