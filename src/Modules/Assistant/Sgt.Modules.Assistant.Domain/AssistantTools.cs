namespace Sgt.Modules.Assistant.Domain;

/// <summary>
/// Asistanın çağırabileceği araçların beyaz listesi (Spec 048 KK3). Liste dışı ad, modelden gelse de çalışmaz;
/// yeni araç = yeni sınıf + bu listeye bir satır (+ Application'da kayıt).
/// </summary>
public static class AssistantTools
{
    public const string DailySummary = "daily_summary";
    public const string LiveFloor = "live_floor";
    public const string PlayerStatus = "player_status";

    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { DailySummary, LiveFloor, PlayerStatus };

    public static IReadOnlyCollection<string> All => Allowed;

    public static bool IsAllowed(string? name) => name is not null && Allowed.Contains(name);
}

/// <summary>
/// Asistanın önerebileceği işlem türleri (Spec 049 KK1-KK2). Beyaz liste: yalnız <see cref="StayRequestCreate"/>.
/// Para hareketi türleri (kasa, chip, ödeme, comp ödemesi, puan→nakit, marker, hesap) hiçbir koşulda öneri olamaz.
/// </summary>
public static class ActionKinds
{
    public const string StayRequestCreate = "stay_request.create";

    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { StayRequestCreate };

    private static readonly string[] MoneyMarkers =
        ["cage", "chip", "cash", "pay", "payout", "comp_payout", "cashback", "points_to_cash", "marker", "account", "buy_in", "refund", "tip", "advance", "payroll", "jackpot"];

    public static bool IsAllowed(string? kind) => kind is not null && Allowed.Contains(kind);

    /// <summary>Tür adı para hareketi çağrıştırıyorsa true (sözcük parçası eşleşmesi; güvenli taraf).</summary>
    public static bool IsMoney(string? kind) =>
        kind is not null && MoneyMarkers.Any(m => kind.Contains(m, StringComparison.OrdinalIgnoreCase));

    public static Sgt.BuildingBlocks.Error? Check(string? kind) =>
        IsMoney(kind) ? AssistantErrors.MoneyActionForbidden : IsAllowed(kind) ? null : AssistantErrors.UnknownActionKind;
}
