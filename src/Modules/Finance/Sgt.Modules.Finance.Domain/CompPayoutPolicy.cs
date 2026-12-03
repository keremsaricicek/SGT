using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

/// <summary>
/// Nakit comp ödeme politikası (tesis ayarı, Spec 019). Tavan: tek ödemede en çok tutar (para birimi bazında).
/// Onay eşiği: ödemenin TRY karşılığı bu tutar ve üstündeyse ikinci kişinin onayı gerekir; 0 = her ödeme dört gözlü (güvenli varsayılan).
/// Günlük limit: bir kasiyerin iş gününde ödediği toplam (TRY karşılığı).
/// </summary>
public sealed record CompPayoutPolicy(IReadOnlyDictionary<string, decimal> SingleOperationCeiling, decimal ApprovalThresholdTry, decimal DailyUserLimitTry)
    : IValidatablePolicy
{
    public static CompPayoutPolicy Default { get; } = new(
        new Dictionary<string, decimal> { ["TRY"] = 500_000m, ["EUR"] = 15_000m, ["GBP"] = 15_000m, ["USD"] = 15_000m },
        25_000m,
        500_000m);

    public Result Validate()
    {
        if (ApprovalThresholdTry < 0m || ApprovalThresholdTry > PolicyChecks.MaxAmount || DailyUserLimitTry <= 0m || DailyUserLimitTry > PolicyChecks.MaxAmount || decimal.Round(ApprovalThresholdTry, 2) != ApprovalThresholdTry || decimal.Round(DailyUserLimitTry, 2) != DailyUserLimitTry)
        {
            return FinanceErrors.InvalidSetting("Onay eşiği negatif olamaz, günlük limit sıfırdan büyük olmalıdır; ikisi de en çok 1 milyar, en çok 2 ondalık.");
        }

        return PolicyChecks.Amounts(SingleOperationCeiling, "Tek ödeme tavanı", allowZero: false);
    }

    internal bool IsAboveCeiling(string currency, decimal amount) =>
        !SingleOperationCeiling.TryGetValue(currency, out var ceiling) || amount > ceiling;

    internal bool RequiresSecondApproval(decimal tryAmount) => tryAmount >= ApprovalThresholdTry;

    internal bool ExceedsDailyLimit(decimal paidTodayTry, decimal tryAmount) => paidTodayTry + tryAmount > DailyUserLimitTry;
}
