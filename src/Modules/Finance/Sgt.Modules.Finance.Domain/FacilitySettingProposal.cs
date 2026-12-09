using Sgt.BuildingBlocks;

namespace Sgt.Modules.Finance.Domain;

public enum SettingChangeKind
{
    Proposed,
    Approved,
    Rejected,
}

/// <summary>Denetime düşecek ayar adımı. ResultVersion yalnız Approved'de.</summary>
public sealed record SettingChange(Guid Id, SettingChangeKind Kind, int? ResultVersion, AuditContext Audit, DateTimeOffset OccurredAt);

/// <summary>
/// Tesis ayarı değişiklik önerisi (Spec 019 KK4): bir kapsamın (tavan, eşik, kur sapması, discount tavanı...) yeni belgesi.
/// Öneren ve onaylayan farklı kişidir (dört göz; ayrı yetki kodları). Onay, belgeyi yeni sürüm olarak ekler; öneri, önerildiği andaki
/// sürüme (BaseVersion) dayanır — bu arada ayar değiştiyse onaylanamaz. Belge kişisel veri içermez.
/// </summary>
public sealed class FacilitySettingProposal
{
    public const int MaxNoteLength = 1000;

    private readonly List<SettingChange> _pending = [];

    private FacilitySettingProposal(
        Guid id, TenantId tenantId, FacilityPolicyScope scope, string document, int baseVersion, string note, AuditContext requestAudit,
        DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, int? resultVersion)
    {
        Id = id;
        TenantId = tenantId;
        Scope = scope;
        Document = document;
        BaseVersion = baseVersion;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        Decision = decision;
        DecisionAudit = decisionAudit;
        ResultVersion = resultVersion;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public FacilityPolicyScope Scope { get; }

    /// <summary>Kanonik JSON belge (doğrulanmış).</summary>
    public string Document { get; }

    public int BaseVersion { get; }

    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public int? ResultVersion { get; private set; }

    public IReadOnlyList<SettingChange> PendingChanges => _pending;

    public void ClearPendingChanges() => _pending.Clear();

    public static Result<FacilitySettingProposal> Propose(
        Guid id, TenantId tenantId, FacilityPolicyScope scope, string document, int baseVersion, string? note, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > MaxNoteLength)
        {
            return FinanceErrors.SettingNoteRequired;
        }

        var normalized = PolicyCatalog.For(scope).Normalize(document);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        var proposal = new FacilitySettingProposal(
            id, tenantId, scope, normalized.Value, baseVersion, note.Trim(), audit, at, FourEyesDecision.Request(audit.Actor), null, null);
        proposal._pending.Add(new SettingChange(Guid.NewGuid(), SettingChangeKind.Proposed, null, audit, at));
        return proposal;
    }

    public static FacilitySettingProposal Restore(
        Guid id, TenantId tenantId, FacilityPolicyScope scope, string document, int baseVersion, string note, AuditContext requestAudit,
        DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit, int? resultVersion) =>
        new(id, tenantId, scope, document, baseVersion, note, requestAudit, requestedAt, decision, decisionAudit, resultVersion);

    /// <summary>Aynı istek anahtarıyla gelen isteğin ilk istekle aynı olup olmadığı (belge kanonik biçimde karşılaştırılır).</summary>
    public bool IsSameRequest(FacilityPolicyScope scope, string canonicalDocument, string? note) =>
        Scope == scope && Document == canonicalDocument && Note == (note ?? string.Empty).Trim();

    /// <summary>
    /// Karar verir. Onayda belge yeniden doğrulanır ve ayar hâlâ BaseVersion'daysa yeni sürüm (BaseVersion + 1) oluşur;
    /// aksi halde istek eskimiştir (SettingChanged).
    /// </summary>
    public Result Decide(bool approve, int currentVersion, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var allowed = Decision.CanDecide(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (approve)
        {
            if (currentVersion != BaseVersion)
            {
                return FinanceErrors.SettingChanged;
            }

            var valid = PolicyCatalog.For(Scope).Normalize(Document);
            if (valid.IsFailure)
            {
                return valid.Error;
            }
        }

        Decision.Decide(audit.Actor, approve, at);
        DecisionAudit = audit;
        ResultVersion = approve ? BaseVersion + 1 : null;
        _pending.Add(new SettingChange(Guid.NewGuid(), approve ? SettingChangeKind.Approved : SettingChangeKind.Rejected, ResultVersion, audit, at));
        return Result.Success();
    }
}
