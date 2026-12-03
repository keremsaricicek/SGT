namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Oyuncu hesabı politikası (tesis ayarı, Spec 017). Tavan: tek işlemde en çok tutar.
/// Discount tavanı: oyuncunun net kaybının yüzdesi (0–100); varsayılan %30.
/// </summary>
public sealed record PlayerAccountPolicy(IReadOnlyDictionary<string, decimal> SingleOperationCeiling, decimal DiscountCeilingPercent)
{
    public static PlayerAccountPolicy Default { get; } = new(
        new Dictionary<string, decimal> { ["TRY"] = 5_000_000m, ["EUR"] = 150_000m, ["GBP"] = 150_000m, ["USD"] = 150_000m },
        30m);

    internal bool IsAboveCeiling(string currency, decimal amount) =>
        !SingleOperationCeiling.TryGetValue(currency, out var ceiling) || amount > ceiling;

    /// <summary>Net kaybın izin verilen en çok discount tutarı; açık aşağı yuvarlama.</summary>
    public decimal MaxDiscount(decimal netLoss) =>
        netLoss <= 0m || DiscountCeilingPercent is < 0m or > 100m
            ? 0m
            : decimal.Round(netLoss * DiscountCeilingPercent / 100m, 2, MidpointRounding.ToZero);
}
