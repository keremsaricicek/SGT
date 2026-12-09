using Sgt.BuildingBlocks;

namespace Sgt.Modules.Audit.Domain;

public enum IncidentCategory
{
    Cheating,
    Theft,
    Dispute,
    Safety,
    Procedure,
    Other,
}

public enum IncidentSeverity
{
    Low,
    Medium,
    High,
}

public enum IncidentStatus
{
    Open,
    ClosePending,
    Closed,
}

public static class IncidentErrors
{
    public static readonly Error InvalidText = new("Audit.IncidentInvalidText", "Başlık, açıklama ve notlar zorunludur ve uzunluk sınırlarına uymalıdır.");
    public static readonly Error InvalidEnum = new("Audit.IncidentInvalidKind", "Geçersiz olay türü veya önem derecesi.");
    public static readonly Error NotFound = new("Audit.IncidentNotFound", "Olay bulunamadı.", ErrorKind.NotFound);
    public static readonly Error DuplicateMismatch = new("Audit.IncidentDuplicateMismatch", "Bu istek anahtarı farklı bir içerik için kullanılmış.", ErrorKind.Conflict);
    public static readonly Error AlreadyClosed = new("Audit.IncidentAlreadyClosed", "Olay kapanmış; değiştirilemez.", ErrorKind.Conflict);
    public static readonly Error ClosePending = new("Audit.IncidentClosePending", "Olay için kapatma onayı bekleniyor.", ErrorKind.Conflict);
    public static readonly Error NotClosePending = new("Audit.IncidentNotClosePending", "Olay için bekleyen bir kapatma isteği yok.", ErrorKind.Conflict);
    public static readonly Error EvidenceRequired = new("Audit.IncidentEvidenceRequired", "Kapatmadan önce en az bir kanıt notu eklenmelidir.");
    public static readonly Error InvalidPage = new("Audit.InvalidPage", "Sayfa imleci veya boyutu geçersiz.");
}

/// <summary>Olay günlüğünde zaman çizelgesi satırı (append-only): her adım Actor/Terminal/ReasonCode/CorrelationId taşır.</summary>
public sealed record IncidentEvent(Guid Id, string Kind, string? Text, AuditContext Audit, DateTimeOffset At);

/// <summary>Kanıt/gözlem notu (append-only; değiştirilmez, silinmez).</summary>
public sealed record IncidentNote(Guid Id, string Text, AuditContext Audit, DateTimeOffset At);

/// <summary>
/// Gözetim olayı. Open → ClosePending (kapatma isteği + çözüm metni) → Closed (farklı kullanıcı onayı) veya reddedilirse Open.
/// Kapanan olay değişmez. Serbest metin alanlarına kişisel/sağlık verisi yazılmaz (oyuncu yalnız numarasıyla anılır).
/// </summary>
public sealed class SurveillanceIncident
{
    public const int MaxTitle = 200;
    public const int MaxLocation = 100;
    public const int MaxReference = 100;
    public const int MaxPlayerNumber = 30;
    public const int MaxDescription = 2000;
    public const int MaxNote = 1000;

    private readonly List<IncidentNote> _notes;
    private readonly List<IncidentEvent> _events;

    private SurveillanceIncident(
        Guid id, TenantId tenantId, string title, IncidentCategory category, IncidentSeverity severity, string location, string? cameraRef,
        string? playerNumber, string description, DateTimeOffset occurredAt, IncidentStatus status, AuditContext openAudit, DateTimeOffset openedAt,
        string? resolution, FourEyesDecision? close, AuditContext? closeRequestAudit, AuditContext? closeDecisionAudit,
        IReadOnlyList<IncidentNote> notes, IReadOnlyList<IncidentEvent> events)
    {
        Id = id;
        TenantId = tenantId;
        Title = title;
        Category = category;
        Severity = severity;
        Location = location;
        CameraRef = cameraRef;
        PlayerNumber = playerNumber;
        Description = description;
        OccurredAt = occurredAt;
        Status = status;
        OpenAudit = openAudit;
        OpenedAt = openedAt;
        Resolution = resolution;
        Close = close;
        CloseRequestAudit = closeRequestAudit;
        CloseDecisionAudit = closeDecisionAudit;
        _notes = [.. notes];
        _events = [.. events];
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Title { get; }

    public IncidentCategory Category { get; }

    public IncidentSeverity Severity { get; }

    public string Location { get; }

    public string? CameraRef { get; }

    public string? PlayerNumber { get; }

    public string Description { get; }

    public DateTimeOffset OccurredAt { get; }

    public IncidentStatus Status { get; private set; }

    public AuditContext OpenAudit { get; }

    public DateTimeOffset OpenedAt { get; }

    public string? Resolution { get; private set; }

    /// <summary>Güncel kapatma isteği/kararı; ClosePending ve Closed'de dolu.</summary>
    public FourEyesDecision? Close { get; private set; }

    public AuditContext? CloseRequestAudit { get; private set; }

    public AuditContext? CloseDecisionAudit { get; private set; }

    public IReadOnlyList<IncidentNote> Notes => _notes;

    public IReadOnlyList<IncidentEvent> Events => _events;

    public static Result<SurveillanceIncident> Open(
        Guid id, TenantId tenantId, string? title, IncidentCategory category, IncidentSeverity severity, string? location, string? cameraRef,
        string? playerNumber, string? description, DateTimeOffset occurredAt, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (!Enum.IsDefined(category) || !Enum.IsDefined(severity))
        {
            return IncidentErrors.InvalidEnum;
        }

        var t = title?.Trim();
        var l = location?.Trim();
        var d = description?.Trim();
        var c = Optional(cameraRef);
        var p = Optional(playerNumber);
        if (string.IsNullOrEmpty(t) || t.Length > MaxTitle || string.IsNullOrEmpty(l) || l.Length > MaxLocation || string.IsNullOrEmpty(d) || d.Length > MaxDescription
            || (c?.Length ?? 0) > MaxReference || (p?.Length ?? 0) > MaxPlayerNumber)
        {
            return IncidentErrors.InvalidText;
        }

        var incident = new SurveillanceIncident(id, tenantId, t, category, severity, l, c, p, d, Micro(occurredAt), IncidentStatus.Open, audit, at, null, null, null, null, [], []);
        incident._events.Add(new IncidentEvent(Guid.NewGuid(), "Opened", t, audit, at));
        return incident;
    }

    public static SurveillanceIncident Restore(
        Guid id, TenantId tenantId, string title, IncidentCategory category, IncidentSeverity severity, string location, string? cameraRef,
        string? playerNumber, string description, DateTimeOffset occurredAt, IncidentStatus status, AuditContext openAudit, DateTimeOffset openedAt,
        string? resolution, FourEyesDecision? close, AuditContext? closeRequestAudit, AuditContext? closeDecisionAudit,
        IReadOnlyList<IncidentNote> notes, IReadOnlyList<IncidentEvent> events) =>
        new(id, tenantId, title, category, severity, location, cameraRef, playerNumber, description, occurredAt, status, openAudit, openedAt, resolution, close, closeRequestAudit, closeDecisionAudit, notes, events);

    /// <summary>Aynı IncidentId ile gelen tekrar isteğin içeriği kayıtla aynı mı (idempotency).</summary>
    public bool IsSameOpening(string? title, IncidentCategory category, IncidentSeverity severity, string? location, string? cameraRef, string? playerNumber, string? description, DateTimeOffset occurredAt) =>
        Title == title?.Trim() && Category == category && Severity == severity && Location == location?.Trim() && CameraRef == Optional(cameraRef)
        && PlayerNumber == Optional(playerNumber) && Description == description?.Trim() && OccurredAt == Micro(occurredAt);

    public Result<IncidentNote> AddNote(Guid noteId, string? text, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == IncidentStatus.Closed)
        {
            return IncidentErrors.AlreadyClosed;
        }

        var t = text?.Trim();
        if (string.IsNullOrEmpty(t) || t.Length > MaxNote)
        {
            return IncidentErrors.InvalidText;
        }

        var note = new IncidentNote(noteId, t, audit, at);
        _notes.Add(note);
        _events.Add(new IncidentEvent(Guid.NewGuid(), "NoteAdded", t, audit, at));
        return note;
    }

    public Result RequestClose(string? resolution, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == IncidentStatus.Closed)
        {
            return IncidentErrors.AlreadyClosed;
        }

        if (Status == IncidentStatus.ClosePending)
        {
            return IncidentErrors.ClosePending;
        }

        var r = resolution?.Trim();
        if (string.IsNullOrEmpty(r) || r.Length > MaxDescription)
        {
            return IncidentErrors.InvalidText;
        }

        if (_notes.Count == 0)
        {
            return IncidentErrors.EvidenceRequired;
        }

        Resolution = r;
        Close = FourEyesDecision.Request(audit.Actor);
        CloseRequestAudit = audit;
        CloseDecisionAudit = null;
        Status = IncidentStatus.ClosePending;
        _events.Add(new IncidentEvent(Guid.NewGuid(), "CloseRequested", r, audit, at));
        return Result.Success();
    }

    public Result DecideClose(bool approve, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (Status == IncidentStatus.Closed)
        {
            return IncidentErrors.AlreadyClosed;
        }

        if (Status != IncidentStatus.ClosePending || Close is null)
        {
            return IncidentErrors.NotClosePending;
        }

        var decided = Close.Decide(audit.Actor, approve, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        CloseDecisionAudit = audit;
        Status = approve ? IncidentStatus.Closed : IncidentStatus.Open;
        _events.Add(new IncidentEvent(Guid.NewGuid(), approve ? "Closed" : "CloseRejected", null, audit, at));
        return Result.Success();
    }

    /// <summary>Veritabanı mikrosaniye tutar; karşılaştırma ve saklama aynı duyarlılıkla yapılır.</summary>
    private static DateTimeOffset Micro(DateTimeOffset value) => new(value.UtcTicks / 10 * 10, TimeSpan.Zero);

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
