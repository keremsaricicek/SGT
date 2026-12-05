using Sgt.BuildingBlocks;

namespace Sgt.Modules.Assistant.Domain;

/// <summary>
/// Oyuncu konaklama talebi (Spec 050): marketing açar, müdür onaylar (dört göz), onaylanınca PR iş listesine düşer.
/// Onaydan sonra alanlar değişmez. Serbest not kişisel/sağlık verisi içermemelidir.
/// </summary>
public sealed class StayRequest
{
    public const int MaxNights = 30;
    public const int MaxGuests = 10;
    public const int MaxNoteLength = 500;

    private StayRequest(
        Guid id, TenantId tenantId, Guid playerId, DateOnly checkIn, DateOnly checkOut, int guests, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, bool viaAssistant, FourEyesDecision decision, AuditContext? decisionAudit)
    {
        Id = id;
        TenantId = tenantId;
        PlayerId = playerId;
        CheckIn = checkIn;
        CheckOut = checkOut;
        Guests = guests;
        Note = note;
        RequestAudit = requestAudit;
        RequestedAt = requestedAt;
        ViaAssistant = viaAssistant;
        Decision = decision;
        DecisionAudit = decisionAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public DateOnly CheckIn { get; }

    public DateOnly CheckOut { get; }

    public int Guests { get; }

    public string Note { get; }

    public AuditContext RequestAudit { get; }

    public DateTimeOffset RequestedAt { get; }

    public bool ViaAssistant { get; }

    public FourEyesDecision Decision { get; }

    public AuditContext? DecisionAudit { get; private set; }

    public static Result<StayRequest> Open(
        Guid id, TenantId tenantId, Guid playerId, DateOnly checkIn, DateOnly checkOut, int guests, string? note,
        AuditContext audit, DateTimeOffset at, DateOnly today, bool viaAssistant)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleanNote = note?.Trim() ?? string.Empty;
        var nights = checkOut.DayNumber - checkIn.DayNumber;
        if (playerId == Guid.Empty || checkIn < today || nights < 1 || nights > MaxNights || guests is < 1 or > MaxGuests || cleanNote.Length > MaxNoteLength)
        {
            return AssistantErrors.InvalidStay;
        }

        return new StayRequest(id, tenantId, playerId, checkIn, checkOut, guests, cleanNote, audit, at, viaAssistant, FourEyesDecision.Request(audit.Actor), null);
    }

    public static StayRequest Restore(
        Guid id, TenantId tenantId, Guid playerId, DateOnly checkIn, DateOnly checkOut, int guests, string note,
        AuditContext requestAudit, DateTimeOffset requestedAt, bool viaAssistant, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, playerId, checkIn, checkOut, guests, note, requestAudit, requestedAt, viaAssistant, decision, decisionAudit);

    public bool IsSameRequest(Guid playerId, DateOnly checkIn, DateOnly checkOut, int guests, string? note) =>
        PlayerId == playerId && CheckIn == checkIn && CheckOut == checkOut && Guests == guests && Note == (note?.Trim() ?? string.Empty);

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var decided = Decision.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        DecisionAudit = audit;
        return Result.Success();
    }
}
