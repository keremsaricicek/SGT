using Sgt.BuildingBlocks;

namespace Sgt.Modules.CasinoPlayer.Domain;

/// <summary>Casino oyuncusu: kişisel bilgiler, kartlar ve kısıtlamalar.</summary>
public sealed class Player
{
    public const int MaxActiveDocuments = 20;

    private readonly List<PlayerCard> _cards = [];
    private readonly List<PlayerRestriction> _restrictions = [];
    private readonly List<PlayerDocument> _documents = [];
    private readonly List<PlayerChange> _pending = [];

    private Player(PlayerId id, TenantId tenantId, PlayerNumber number, PlayerDetails details)
    {
        Id = id;
        TenantId = tenantId;
        Number = number;
        Details = details;
    }

    public PlayerId Id { get; }

    public TenantId TenantId { get; }

    public PlayerNumber Number { get; }

    public PlayerDetails Details { get; private set; }

    public IReadOnlyList<PlayerCard> Cards => _cards;

    public PlayerCard? ActiveCard => _cards.SingleOrDefault(c => c.IsActive);

    public IReadOnlyList<PlayerRestriction> Restrictions => _restrictions;

    public PlayerPreferences Preferences { get; private set; } = PlayerPreferences.Empty;

    public IReadOnlyList<PlayerDocument> Documents => _documents;

    /// <summary>Sorumlu host (kullanıcı); atanmamışsa null (Spec 020).</summary>
    public UserId? HostId { get; private set; }

    public IReadOnlyList<PlayerChange> PendingChanges => _pending;

    public static Result<Player> Register(
        PlayerId id, TenantId tenantId, PlayerNumber number, PlayerDetails details, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(details);
        var normalized = details.Normalize(today);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        var player = new Player(id, tenantId, number, normalized.Value);
        player.Record(PlayerChangeKind.Registered, string.Empty, audit, at);
        return player;
    }

    public static Player Restore(
        PlayerId id, TenantId tenantId, PlayerNumber number, PlayerDetails details,
        IEnumerable<PlayerCard> cards, IEnumerable<PlayerRestriction> restrictions, UserId? hostId = null,
        IEnumerable<PlayerDocument>? documents = null, PlayerPreferences? preferences = null)
    {
        var player = new Player(id, tenantId, number, details);
        player._cards.AddRange(cards);
        player._restrictions.AddRange(restrictions);
        player.HostId = hostId;
        player._documents.AddRange(documents ?? []);
        player.Preferences = preferences ?? PlayerPreferences.Empty;
        return player;
    }

    public Result UpdateDetails(PlayerDetails details, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(details);
        var normalized = details.Normalize(today);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        Details = normalized.Value;
        Record(PlayerChangeKind.DetailsUpdated, string.Empty, audit, at);
        return Result.Success();
    }

    /// <summary>Yeni kart verir; varsa önceki aktif kart iptal edilir (KK7).</summary>
    public Result IssueCard(CardNumber number, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(number);
        if (IsRestricted(at))
        {
            return PlayerErrors.PlayerRestricted;
        }

        ActiveCard?.Cancel(at);
        _cards.Add(new PlayerCard(number, at));
        Record(PlayerChangeKind.CardIssued, number.Value, audit, at);
        return Result.Success();
    }

    public Result CancelCard(AuditContext audit, DateTimeOffset at)
    {
        var card = ActiveCard;
        if (card is null)
        {
            return PlayerErrors.NoActiveCard;
        }

        card.Cancel(at);
        Record(PlayerChangeKind.CardCancelled, card.Number.Value, audit, at);
        return Result.Success();
    }

    public Result<Guid> AddRestriction(RestrictionType type, string? note, DateTimeOffset? until, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (until is { } end && end <= at)
        {
            return PlayerErrors.RestrictionEndInPast;
        }

        if (_restrictions.Any(r => r.Type == type && r.IsActiveAt(at)))
        {
            return PlayerErrors.RestrictionAlreadyActive;
        }

        var restriction = new PlayerRestriction(Guid.NewGuid(), type, string.IsNullOrWhiteSpace(note) ? null : note.Trim(), until, audit.Actor, at);
        _restrictions.Add(restriction);
        Record(PlayerChangeKind.RestrictionAdded, type.ToString(), audit, at);
        return restriction.Id;
    }

    /// <summary>Dört göz: ekleyen kişi kaldıramaz (KK9).</summary>
    public Result RemoveRestriction(Guid restrictionId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var restriction = _restrictions.SingleOrDefault(r => r.Id == restrictionId && r.IsActiveAt(at));
        if (restriction is null)
        {
            return PlayerErrors.RestrictionNotFound;
        }

        if (restriction.AddedBy == audit.Actor)
        {
            return PlayerErrors.FourEyesRequired;
        }

        restriction.Remove(audit.Actor, at);
        Record(PlayerChangeKind.RestrictionRemoved, restriction.Type.ToString(), audit, at);
        return Result.Success();
    }

    public Result UpdatePreferences(PlayerPreferences preferences, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(audit);
        var normalized = preferences.Normalize();
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        Preferences = normalized.Value;
        Record(PlayerChangeKind.PreferencesUpdated, string.Empty, audit, at);
        return Result.Success();
    }

    /// <summary>Giriş kararını geçmişe yazar (Spec 023 KK6); detay yalnızca neden adıdır.</summary>
    public void RecordEntry(EntryOutcome outcome, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(audit);
        var (kind, detail) = outcome.Decision switch
        {
            EntryDecision.Allowed => (PlayerChangeKind.EntryAdmitted, string.Empty),
            EntryDecision.AllowedWithWarning => (PlayerChangeKind.EntryWarned, string.Join(',', outcome.Warnings)),
            _ => (PlayerChangeKind.EntryDenied, outcome.Reason.ToString()!),
        };
        Record(kind, detail, audit, at);
    }

    /// <summary>Host atar; null kaldırır. Aynı host'u tekrar atamak hatadır.</summary>
    public Result AssignHost(UserId? host, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (HostId == host)
        {
            return PlayerErrors.HostUnchanged;
        }

        HostId = host;
        Record(host is null ? PlayerChangeKind.HostUnassigned : PlayerChangeKind.HostAssigned, string.Empty, audit, at);
        return Result.Success();
    }

    /// <summary>Belge üst verisini ekler; içerik doğrulaması ve depolama uygulama katmanındadır (Spec 021).</summary>
    public Result<Guid> AddDocument(
        Guid documentId, PlayerDocumentKind kind, string? fileName, string contentType, long sizeBytes, string sha256, string storageKey,
        AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var cleaned = PlayerDocument.CleanFileName(fileName);
        if (cleaned is null)
        {
            return PlayerErrors.FileNameInvalid;
        }

        if (_documents.Count(d => !d.IsArchived) >= MaxActiveDocuments)
        {
            return PlayerErrors.DocumentLimitReached;
        }

        _documents.Add(PlayerDocument.Create(documentId, kind, cleaned, contentType, sizeBytes, sha256, storageKey, audit.Actor, at));
        Record(PlayerChangeKind.DocumentUploaded, kind.ToString(), audit, at);
        return documentId;
    }

    /// <summary>İçerik görüntülendi/indirildi; denetime düşer (KK6).</summary>
    public Result<PlayerDocument> OpenDocument(Guid documentId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var document = _documents.SingleOrDefault(d => d.Id == documentId && !d.IsArchived);
        if (document is null)
        {
            return PlayerErrors.DocumentNotFound;
        }

        Record(PlayerChangeKind.DocumentViewed, document.Kind.ToString(), audit, at);
        return document;
    }

    public Result ArchiveDocument(Guid documentId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var document = _documents.SingleOrDefault(d => d.Id == documentId && !d.IsArchived);
        if (document is null)
        {
            return PlayerErrors.DocumentNotFound;
        }

        document.Archive(audit.Actor, at);
        Record(PlayerChangeKind.DocumentArchived, document.Kind.ToString(), audit, at);
        return Result.Success();
    }

    /// <summary>Değer veren işlemi engelleyen aktif kısıt var mı (yasak, kendini dışlama).</summary>
    public bool IsRestricted(DateTimeOffset at) => _restrictions.Any(r => r.Blocks && r.IsActiveAt(at));

    /// <summary>Yalnızca uyarı üreten aktif kısıt var mı (kara liste).</summary>
    public bool HasWarning(DateTimeOffset at) => _restrictions.Any(r => !r.Blocks && r.IsActiveAt(at));

    public void ClearPendingChanges() => _pending.Clear();

    private void Record(PlayerChangeKind kind, string detail, AuditContext audit, DateTimeOffset at) =>
        _pending.Add(new PlayerChange(Guid.NewGuid(), kind, detail, audit, at));
}
