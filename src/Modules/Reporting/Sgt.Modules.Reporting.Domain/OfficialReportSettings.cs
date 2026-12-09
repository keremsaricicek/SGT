using Sgt.BuildingBlocks;

namespace Sgt.Modules.Reporting.Domain;

/// <summary>
/// Resmi rapor ayarı (Spec 081). Vergi/eşik kuralları henüz gelmedi: varsayılan KAPALI ve eşiksiz. Eşik para birimi başına (boş = izlenmez),
/// vergi oranı yüzde (boş = yok). Tutarlar ondalık ve 2 haneye kadar; serbest alana kişisel veri yazılmaz (vergi no tesisin numarasıdır).
/// </summary>
public sealed record OfficialReportSettings(bool Enabled, IReadOnlyDictionary<string, decimal> Thresholds, decimal? TaxPercent, string? TaxNumber)
{
    public const int MaxTaxNumber = 30;
    public const decimal MaxThreshold = 1_000_000_000m;

    public static readonly IReadOnlyList<string> Currencies = ["TRY", "EUR", "GBP", "USD"];

    public static OfficialReportSettings Default { get; } = new(false, new Dictionary<string, decimal>(), null, null);

    public static Result<OfficialReportSettings> Create(bool enabled, IReadOnlyDictionary<string, decimal?>? thresholds, decimal? taxPercent, string? taxNumber)
    {
        var map = new Dictionary<string, decimal>();
        foreach (var (key, value) in thresholds ?? new Dictionary<string, decimal?>())
        {
            var code = key?.Trim().ToUpperInvariant();
            if (code is null || !Currencies.Contains(code))
            {
                return ReportingErrors.UnsupportedCurrency;
            }

            if (value is null)
            {
                continue;
            }

            if (value <= 0m || value > MaxThreshold || decimal.Round(value.Value, 2) != value || !map.TryAdd(code, value.Value))
            {
                return ReportingErrors.InvalidThreshold;
            }
        }

        if (taxPercent is { } p && (p < 0m || p > 100m || decimal.Round(p, 2) != p))
        {
            return ReportingErrors.InvalidTaxPercent;
        }

        var number = string.IsNullOrWhiteSpace(taxNumber) ? null : taxNumber.Trim();
        return number is { Length: > MaxTaxNumber } ? ReportingErrors.InvalidTaxNumber : new OfficialReportSettings(enabled, map, taxPercent, number);
    }

    public bool SameAs(OfficialReportSettings other) =>
        Enabled == other.Enabled && TaxPercent == other.TaxPercent && TaxNumber == other.TaxNumber
        && Thresholds.Count == other.Thresholds.Count && Thresholds.All(t => other.Thresholds.TryGetValue(t.Key, out var v) && v == t.Value);
}

/// <summary>Resmi rapor ayar önerisi (dört göz): onaylanan en son öneri yürürlüktedir. Öneren onaylayamaz; aynı anda tek bekleyen öneri.</summary>
public sealed class OfficialSettingsProposal
{
    private OfficialSettingsProposal(Guid id, TenantId tenantId, OfficialReportSettings settings, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        Settings = settings;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public OfficialReportSettings Settings { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static OfficialSettingsProposal Propose(Guid id, TenantId tenantId, OfficialReportSettings settings, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return new OfficialSettingsProposal(id, tenantId, settings, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static OfficialSettingsProposal Restore(
        Guid id, TenantId tenantId, OfficialReportSettings settings, AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, settings, requestAudit, requestedAt, decision, decisionAudit);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsSuccess)
        {
            DecisionAudit = audit;
        }

        return decided;
    }
}
