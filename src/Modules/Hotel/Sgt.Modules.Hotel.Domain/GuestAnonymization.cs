using Sgt.BuildingBlocks;

namespace Sgt.Modules.Hotel.Domain;

/// <summary>Misafir anonimleştirme talebi (Spec 054 KK1, ADR-0010): dört göz; onaylayan talep eden olamaz. Onayda misafir kaydı <see cref="Guest.Anonymize"/> ile değişir.</summary>
public sealed class GuestAnonymization
{
    private readonly List<HotelChange> _pending = [];

    private GuestAnonymization(Guid id, TenantId tenantId, Guid guestId, FourEyesDecision decision, DateTimeOffset requestedAt)
    {
        Id = id;
        TenantId = tenantId;
        GuestId = guestId;
        Decision = decision;
        RequestedAt = requestedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid GuestId { get; }

    public FourEyesDecision Decision { get; }

    public DateTimeOffset RequestedAt { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public IReadOnlyList<HotelChange> PendingChanges => _pending;

    public static Result<GuestAnonymization> Request(Guid id, Guest guest, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(guest);
        ArgumentNullException.ThrowIfNull(audit);
        if (guest.IsAnonymized)
        {
            return HotelErrors.GuestAlreadyAnonymized;
        }

        var request = new GuestAnonymization(id, guest.TenantId, guest.Id, FourEyesDecision.Request(audit.Actor), at);
        request._pending.Add(HotelChange.Of("GuestAnonymizationRequested", $"misafir {guest.Id}", audit, at));
        return request;
    }

    public static GuestAnonymization Restore(Guid id, TenantId tenantId, Guid guestId, FourEyesDecision decision, DateTimeOffset requestedAt) =>
        new(id, tenantId, guestId, decision, requestedAt);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        DecisionAudit = audit;
        _pending.Add(HotelChange.Of(approve ? "GuestAnonymizationApproved" : "GuestAnonymizationRejected", $"misafir {GuestId}", audit, at));
        return Result.Success();
    }

    public void ClearPendingChanges() => _pending.Clear();
}
