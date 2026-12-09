using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Marker (kredi) politikası (tesis ayarı, Spec 018). Tavan: tek marker'da en çok anapara; vade: yarından en çok MaxTermDays gün sonrası.
/// </summary>
public sealed record MarkerPolicy(IReadOnlyDictionary<string, decimal> SingleMarkerCeiling, int MaxTermDays)
    : IValidatablePolicy
{
    public static MarkerPolicy Default { get; } = new(
        new Dictionary<string, decimal> { ["TRY"] = 2_000_000m, ["EUR"] = 60_000m, ["GBP"] = 60_000m, ["USD"] = 60_000m },
        60);

    public Result Validate() =>
        MaxTermDays is < 1 or > 365
            ? FinanceErrors.InvalidSetting("En uzun vade 1–365 gün olmalıdır.")
            : PolicyChecks.Amounts(SingleMarkerCeiling, "Tek marker tavanı", allowZero: false);

    internal bool IsAboveCeiling(string currency, decimal amount) =>
        !SingleMarkerCeiling.TryGetValue(currency, out var ceiling) || amount > ceiling;

    internal bool IsValidDueDate(DateOnly today, DateOnly dueDate) => dueDate > today && dueDate <= today.AddDays(MaxTermDays);
}
