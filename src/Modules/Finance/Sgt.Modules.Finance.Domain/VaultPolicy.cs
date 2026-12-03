using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Ana kasa politikası (tesis ayarı, Spec 015). Tavan: tek işlemde bir satırın en çok tutarı.
/// Dış işlem eşiği: bu tutar ve üstündeki satır içeren dış işlem dört gözlüdür; 0 = her dış işlem dört gözlü (güvenli varsayılan).
/// </summary>
public sealed record VaultPolicy(IReadOnlyDictionary<string, decimal> SingleOperationCeiling, IReadOnlyDictionary<string, decimal> ExternalApprovalThreshold)
    : IValidatablePolicy
{
    public static VaultPolicy Default { get; } = new(
        new Dictionary<string, decimal> { ["TRY"] = 5_000_000m, ["EUR"] = 150_000m, ["GBP"] = 150_000m, ["USD"] = 150_000m },
        new Dictionary<string, decimal> { ["TRY"] = 0m, ["EUR"] = 0m, ["GBP"] = 0m, ["USD"] = 0m });

    public Result Validate()
    {
        var ceiling = PolicyChecks.Amounts(SingleOperationCeiling, "Tek işlem tavanı", allowZero: false);
        return ceiling.IsFailure ? ceiling : PolicyChecks.Amounts(ExternalApprovalThreshold, "Dış işlem onay eşiği", allowZero: true);
    }

    internal bool IsAboveCeiling(DrawerAmount line) =>
        !SingleOperationCeiling.TryGetValue(line.Currency, out var ceiling) || line.Amount > ceiling;

    /// <summary>Devir ve sayım her zaman dört gözlüdür; dış işlem eşik ve üstündeyse dört gözlüdür.</summary>
    internal bool RequiresSecondApproval(VaultOperationKind kind, IEnumerable<DrawerAmount> lines)
    {
        if (kind is not (VaultOperationKind.ExternalIn or VaultOperationKind.ExternalOut))
        {
            return true;
        }

        return lines.Any(l => !ExternalApprovalThreshold.TryGetValue(l.Currency, out var threshold) || l.Amount >= threshold);
    }
}
