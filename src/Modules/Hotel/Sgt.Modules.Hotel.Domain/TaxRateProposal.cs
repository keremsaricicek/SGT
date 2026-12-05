using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Tesis varsayılan vergi oranı önerisi (Spec 042 KK8); dört göz: onaylayan öneren olamaz. Geçerli oran = son onaylanan öneri.</summary>
public sealed class TaxRateProposal
{
    private readonly List<HotelChange> _pending = [];

    private TaxRateProposal(Guid id, TenantId tenantId, decimal ratePercent, FourEyesDecision decision, DateTimeOffset proposedAt)
    {
        Id = id;
        TenantId = tenantId;
        RatePercent = ratePercent;
        Decision = decision;
        ProposedAt = proposedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public decimal RatePercent { get; }

    public FourEyesDecision Decision { get; }

    public DateTimeOffset ProposedAt { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<TaxRateProposal> Propose(Guid id, TenantId tenantId, decimal ratePercent, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!HotelRules.IsTaxRate(ratePercent))
        {
            return HotelErrors.InvalidTaxRate;
        }

        var p = new TaxRateProposal(id, tenantId, ratePercent, FourEyesDecision.Request(audit.Actor), at);
        p._pending.Add(HotelChange.Of("TaxRateProposed", $"%{ratePercent}", audit, at));
        return p;
    }

    public static TaxRateProposal Restore(Guid id, TenantId tenantId, decimal ratePercent, FourEyesDecision decision, DateTimeOffset proposedAt) =>
        new(id, tenantId, ratePercent, decision, proposedAt);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        DecisionAudit = audit;
        _pending.Add(HotelChange.Of(approve ? "TaxRateApproved" : "TaxRateRejected", $"%{RatePercent}", audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
