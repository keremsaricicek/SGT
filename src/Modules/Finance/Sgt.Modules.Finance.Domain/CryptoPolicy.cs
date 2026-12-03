namespace Sgt.Modules.Finance.Domain;

/// <summary>Kripto alımı politikası (tesis ayarı, Spec 018): izinli ağlar ve tek kayıt tavanı (karşılık tutarı).</summary>
public sealed record CryptoPolicy(IReadOnlySet<string> Networks, IReadOnlyDictionary<string, decimal> SingleOperationCeiling)
{
    public static CryptoPolicy Default { get; } = new(
        new HashSet<string>(StringComparer.Ordinal) { "BTC", "ETH", "USDT-TRC20", "USDT-ERC20", "USDC-ERC20", "LTC" },
        new Dictionary<string, decimal> { ["TRY"] = 5_000_000m, ["EUR"] = 150_000m, ["GBP"] = 150_000m, ["USD"] = 150_000m });

    internal bool IsAboveCeiling(string currency, decimal amount) =>
        !SingleOperationCeiling.TryGetValue(currency, out var ceiling) || amount > ceiling;
}
