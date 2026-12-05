using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>
/// Eklenip dört gözle kaldırılabilen kayıt tabanı (oyun yasağı, kara liste). Kaldıran kişi ekleyen olamaz; kaldırma tek seferliktir.
/// Kayıt silinmez; kaldırma kaldırma bilgisini yazar.
/// </summary>
public abstract class ReversibleRecord
{
    protected ReversibleRecord(Guid id, TenantId tenantId, AuditContext addedAudit, DateTimeOffset addedAt, AuditContext? removedAudit, DateTimeOffset? removedAt)
    {
        Id = id;
        TenantId = tenantId;
        AddedAudit = addedAudit;
        AddedAt = addedAt;
        RemovedAudit = removedAudit;
        RemovedAt = removedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public AuditContext AddedAudit { get; }

    public DateTimeOffset AddedAt { get; }

    public AuditContext? RemovedAudit { get; private set; }

    public DateTimeOffset? RemovedAt { get; private set; }

    public bool IsActive => RemovedAt is null;

    public Result CanRemove(UserId by)
    {
        if (!IsActive)
        {
            return HrErrors.AlreadyRemoved;
        }

        return by == AddedAudit.Actor ? FourEyesDecision.SameUser : Result.Success();
    }

    public Result Remove(AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var allowed = CanRemove(audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        RemovedAudit = audit;
        RemovedAt = at;
        return Result.Success();
    }

    protected static Result<string> ValidReason(string? reason)
    {
        var text = reason?.Trim() ?? string.Empty;
        return text.Length is < 3 or > 200 ? HrErrors.InvalidReason : text;
    }
}

/// <summary>Personel oyun yasağı (Spec 040 KK2). Personel oyuncu kaydına bağlıysa o oyuncu için yasak geçerlidir.</summary>
public sealed class GamingBan : ReversibleRecord
{
    private GamingBan(
        Guid id, TenantId tenantId, EmployeeId employeeId, string reason, AuditContext addedAudit, DateTimeOffset addedAt, AuditContext? removedAudit, DateTimeOffset? removedAt)
        : base(id, tenantId, addedAudit, addedAt, removedAudit, removedAt)
    {
        EmployeeId = employeeId;
        Reason = reason;
    }

    public EmployeeId EmployeeId { get; }

    /// <summary>Kısa gerekçe; kişisel/sağlık verisi yazılmaz.</summary>
    public string Reason { get; }

    public static Result<GamingBan> Add(Guid id, Employee employee, string? reason, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var valid = ValidReason(reason);
        return valid.IsFailure ? valid.Error : new GamingBan(id, employee.TenantId, employee.Id, valid.Value, audit, at, null, null);
    }

    public static GamingBan Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, string reason, AuditContext addedAudit, DateTimeOffset addedAt, AuditContext? removedAudit, DateTimeOffset? removedAt) =>
        new(id, tenantId, employeeId, reason, addedAudit, addedAt, removedAudit, removedAt);

    public bool IsSameAs(EmployeeId employeeId, string? reason) => EmployeeId == employeeId && Reason == reason?.Trim();
}

/// <summary>Personel kara listesi (Spec 040 KK3): kimlik (tür + numara) ve ad. Listedeki kimlik işe alınamaz.</summary>
public sealed class StaffBlacklistEntry : ReversibleRecord
{
    private StaffBlacklistEntry(
        Guid id, TenantId tenantId, IdentityDocumentType documentType, string documentNumber, string firstName, string lastName, string reason,
        AuditContext addedAudit, DateTimeOffset addedAt, AuditContext? removedAudit, DateTimeOffset? removedAt)
        : base(id, tenantId, addedAudit, addedAt, removedAudit, removedAt)
    {
        DocumentType = documentType;
        DocumentNumber = documentNumber;
        FirstName = firstName;
        LastName = lastName;
        Reason = reason;
    }

    public IdentityDocumentType DocumentType { get; }

    public string DocumentNumber { get; }

    public string FirstName { get; }

    public string LastName { get; }

    public string Reason { get; }

    public string MaskedDocumentNumber => IdentityNumber.Mask(DocumentNumber);

    public static Result<StaffBlacklistEntry> Add(
        Guid id, TenantId tenantId, IdentityDocumentType type, string? documentNumber, string? firstName, string? lastName, string? reason, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var number = IdentityNumber.Normalize(documentNumber);
        var first = firstName?.Trim() ?? string.Empty;
        var last = lastName?.Trim() ?? string.Empty;
        if (!Enum.IsDefined(type) || number.Length is 0 or > 30)
        {
            return HrErrors.DocumentRequired;
        }

        if (first.Length is 0 or > 100 || last.Length is 0 or > 100)
        {
            return HrErrors.NameRequired;
        }

        var valid = ValidReason(reason);
        return valid.IsFailure ? valid.Error : new StaffBlacklistEntry(id, tenantId, type, number, first, last, valid.Value, audit, at, null, null);
    }

    public static StaffBlacklistEntry Restore(
        Guid id, TenantId tenantId, IdentityDocumentType type, string documentNumber, string firstName, string lastName, string reason,
        AuditContext addedAudit, DateTimeOffset addedAt, AuditContext? removedAudit, DateTimeOffset? removedAt) =>
        new(id, tenantId, type, documentNumber, firstName, lastName, reason, addedAudit, addedAt, removedAudit, removedAt);

    public bool IsSameAs(IdentityDocumentType type, string? documentNumber, string? firstName, string? lastName, string? reason) =>
        DocumentType == type && DocumentNumber == IdentityNumber.Normalize(documentNumber) && FirstName == firstName?.Trim() && LastName == lastName?.Trim() && Reason == reason?.Trim();
}

public enum BackgroundCheckKind
{
    Criminal,
    Reference,
    Credit,
    Licensing,
}

public enum BackgroundCheckResult
{
    Pending,
    Passed,
    Failed,
}

/// <summary>Geçmiş kontrolü kaydı (Spec 040 KK1): personel veya aday için; append-only, en son kayıt güncel sayılır. Ayrıntı/sağlık verisi yazılmaz.</summary>
public sealed class BackgroundCheck
{
    private BackgroundCheck(
        Guid id, TenantId tenantId, EmployeeId? employeeId, Guid? candidateId, BackgroundCheckKind kind, BackgroundCheckResult result, DateOnly? validUntil,
        AuditContext audit, DateTimeOffset recordedAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        CandidateId = candidateId;
        Kind = kind;
        Result = result;
        ValidUntil = validUntil;
        Audit = audit;
        RecordedAt = recordedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId? EmployeeId { get; }

    public Guid? CandidateId { get; }

    public BackgroundCheckKind Kind { get; }

    public BackgroundCheckResult Result { get; }

    public DateOnly? ValidUntil { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset RecordedAt { get; }

    public static Result<BackgroundCheck> ForEmployee(
        Guid id, Employee employee, BackgroundCheckKind kind, BackgroundCheckResult result, DateOnly? validUntil, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        var active = employee.EnsureActive();
        return active.IsFailure ? active.Error : Create(id, employee.TenantId, employee.Id, null, kind, result, validUntil, today, audit, at);
    }

    public static Result<BackgroundCheck> ForCandidate(
        Guid id, Candidate candidate, BackgroundCheckKind kind, BackgroundCheckResult result, DateOnly? validUntil, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return Create(id, candidate.TenantId, null, candidate.Id, kind, result, validUntil, today, audit, at);
    }

    private static Result<BackgroundCheck> Create(
        Guid id, TenantId tenantId, EmployeeId? employeeId, Guid? candidateId, BackgroundCheckKind kind, BackgroundCheckResult result, DateOnly? validUntil, DateOnly today,
        AuditContext audit, DateTimeOffset at) =>
        !Enum.IsDefined(kind) || !Enum.IsDefined(result) || (validUntil is { } until && until < today)
            ? HrErrors.InvalidBackgroundCheck
            : new BackgroundCheck(id, tenantId, employeeId, candidateId, kind, result, validUntil, audit, at);

    public static BackgroundCheck Restore(
        Guid id, TenantId tenantId, EmployeeId? employeeId, Guid? candidateId, BackgroundCheckKind kind, BackgroundCheckResult result, DateOnly? validUntil,
        AuditContext audit, DateTimeOffset recordedAt) =>
        new(id, tenantId, employeeId, candidateId, kind, result, validUntil, audit, recordedAt);

    public bool IsSameAs(EmployeeId? employeeId, Guid? candidateId, BackgroundCheckKind kind, BackgroundCheckResult result, DateOnly? validUntil) =>
        EmployeeId == employeeId && CandidateId == candidateId && Kind == kind && Result == result && ValidUntil == validUntil;
}

/// <summary>Performans değerlendirmesi (Spec 040 KK4): dönem, puan 1-5, yorum; append-only.</summary>
public sealed class PerformanceReview
{
    private PerformanceReview(
        Guid id, TenantId tenantId, EmployeeId employeeId, DateOnly periodStart, DateOnly periodEnd, int score, string comment, AuditContext audit, DateTimeOffset recordedAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        PeriodStart = periodStart;
        PeriodEnd = periodEnd;
        Score = score;
        Comment = comment;
        Audit = audit;
        RecordedAt = recordedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public DateOnly PeriodStart { get; }

    public DateOnly PeriodEnd { get; }

    public int Score { get; }

    /// <summary>Kısa yorum; kişisel/sağlık verisi yazılmaz.</summary>
    public string Comment { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset RecordedAt { get; }

    public static Result<PerformanceReview> Record(
        Guid id, Employee employee, DateOnly periodStart, DateOnly periodEnd, int score, string? comment, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var text = comment?.Trim() ?? string.Empty;
        return periodStart > periodEnd || periodEnd > today || periodStart.Year < 2000 || score is < 1 or > 5 || text.Length > 500
            ? HrErrors.InvalidPerformance
            : new PerformanceReview(id, employee.TenantId, employee.Id, periodStart, periodEnd, score, text, audit, at);
    }

    public static PerformanceReview Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, DateOnly periodStart, DateOnly periodEnd, int score, string comment, AuditContext audit, DateTimeOffset recordedAt) =>
        new(id, tenantId, employeeId, periodStart, periodEnd, score, comment, audit, recordedAt);

    public bool IsSameAs(EmployeeId employeeId, DateOnly periodStart, DateOnly periodEnd, int score, string? comment) =>
        EmployeeId == employeeId && PeriodStart == periodStart && PeriodEnd == periodEnd && Score == score && Comment == (comment?.Trim() ?? string.Empty);
}

public enum DisciplineKind
{
    Verbal,
    Written,
    Final,
    Suspension,
}

/// <summary>Disiplin kaydı (Spec 040 KK4): tür, tarih, kısa açıklama; append-only.</summary>
public sealed class DisciplineRecord
{
    private DisciplineRecord(Guid id, TenantId tenantId, EmployeeId employeeId, DisciplineKind kind, DateOnly date, string description, AuditContext audit, DateTimeOffset recordedAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Kind = kind;
        Date = date;
        Description = description;
        Audit = audit;
        RecordedAt = recordedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public DisciplineKind Kind { get; }

    public DateOnly Date { get; }

    /// <summary>Kısa açıklama; kişisel/sağlık verisi yazılmaz.</summary>
    public string Description { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset RecordedAt { get; }

    public static Result<DisciplineRecord> Record(Guid id, Employee employee, DisciplineKind kind, DateOnly date, string? description, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var text = description?.Trim() ?? string.Empty;
        return !Enum.IsDefined(kind) || date > today || date.Year < 2000 || text.Length is < 3 or > 500
            ? HrErrors.InvalidDiscipline
            : new DisciplineRecord(id, employee.TenantId, employee.Id, kind, date, text, audit, at);
    }

    public static DisciplineRecord Restore(Guid id, TenantId tenantId, EmployeeId employeeId, DisciplineKind kind, DateOnly date, string description, AuditContext audit, DateTimeOffset recordedAt) =>
        new(id, tenantId, employeeId, kind, date, description, audit, recordedAt);

    public bool IsSameAs(EmployeeId employeeId, DisciplineKind kind, DateOnly date, string? description) =>
        EmployeeId == employeeId && Kind == kind && Date == date && Description == (description?.Trim() ?? string.Empty);
}

public enum CandidateStage
{
    Applied,
    Interview,
    Offer,
    Hired,
    Rejected,
    Withdrawn,
}

/// <summary>Aday aşama geçmişi satırı (append-only). Seq 1 başvurudur (From yok).</summary>
public sealed record CandidateStageChange(Guid CandidateId, int Seq, CandidateStage? From, CandidateStage To, AuditContext Audit, DateTimeOffset At);

/// <summary>
/// Aday (Spec 040 KK5). Aşamalar Applied → Interview → Offer → Hired; Rejected/Withdrawn Hired dışında her açık aşamadan. Hired yalnız
/// <see cref="Hire"/> ile (personel kaydı aynı işlemde oluşur). Her geçiş geçmişe eklenir.
/// </summary>
public sealed class Candidate
{
    private static readonly Dictionary<CandidateStage, CandidateStage[]> Allowed = new()
    {
        [CandidateStage.Applied] = [CandidateStage.Interview, CandidateStage.Rejected, CandidateStage.Withdrawn],
        [CandidateStage.Interview] = [CandidateStage.Offer, CandidateStage.Rejected, CandidateStage.Withdrawn],
        [CandidateStage.Offer] = [CandidateStage.Hired, CandidateStage.Rejected, CandidateStage.Withdrawn],
    };

    private Candidate(
        Guid id, TenantId tenantId, string firstName, string lastName, string? contact, string position, CandidateStage stage, int revision, Guid? hiredEmployeeId,
        AuditContext createdAudit, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        FirstName = firstName;
        LastName = lastName;
        Contact = contact;
        Position = position;
        Stage = stage;
        Revision = revision;
        HiredEmployeeId = hiredEmployeeId;
        CreatedAudit = createdAudit;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string FirstName { get; }

    public string LastName { get; }

    /// <summary>İletişim (telefon/e-posta); kişisel veridir, şifreli saklanır.</summary>
    public string? Contact { get; }

    public string Position { get; }

    public CandidateStage Stage { get; private set; }

    /// <summary>Geçmiş sırası sayacı (son Seq); eşzamanlı geçişleri veritabanında yarıştırır.</summary>
    public int Revision { get; private set; }

    public Guid? HiredEmployeeId { get; private set; }

    public AuditContext CreatedAudit { get; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<Candidate> Create(Guid id, TenantId tenantId, string? firstName, string? lastName, string? contact, string? position, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        var first = firstName?.Trim() ?? string.Empty;
        var last = lastName?.Trim() ?? string.Empty;
        var pos = position?.Trim() ?? string.Empty;
        var contactText = string.IsNullOrWhiteSpace(contact) ? null : contact.Trim();
        return first.Length is 0 or > 100 || last.Length is 0 or > 100 || pos.Length is 0 or > 100 || contactText?.Length > 100
            ? HrErrors.InvalidCandidate
            : new Candidate(id, tenantId, first, last, contactText, pos, CandidateStage.Applied, 1, null, audit, at);
    }

    public static Candidate Restore(
        Guid id, TenantId tenantId, string firstName, string lastName, string? contact, string position, CandidateStage stage, int revision, Guid? hiredEmployeeId,
        AuditContext createdAudit, DateTimeOffset createdAt) =>
        new(id, tenantId, firstName, lastName, contact, position, stage, revision, hiredEmployeeId, createdAudit, createdAt);

    /// <summary>Başvuru satırı (Seq 1); aday oluşturulurken kaydedilir.</summary>
    public CandidateStageChange Application() => new(Id, 1, null, CandidateStage.Applied, CreatedAudit, CreatedAt);

    public bool IsSameApplication(string? firstName, string? lastName, string? contact, string? position) =>
        FirstName == firstName?.Trim() && LastName == lastName?.Trim() && Contact == (string.IsNullOrWhiteSpace(contact) ? null : contact.Trim()) && Position == position?.Trim();

    public Result<CandidateStageChange> MoveTo(CandidateStage target, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (target == CandidateStage.Hired)
        {
            return HrErrors.HireRequiresCommand;
        }

        return Transition(target, null, audit, at);
    }

    public Result<CandidateStageChange> Hire(Guid employeeId, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(audit);
        return Stage == CandidateStage.Offer ? Transition(CandidateStage.Hired, employeeId, audit, at) : HrErrors.CandidateNotInOffer;
    }

    private Result<CandidateStageChange> Transition(CandidateStage target, Guid? employeeId, AuditContext audit, DateTimeOffset at)
    {
        if (!Allowed.TryGetValue(Stage, out var next) || !next.Contains(target))
        {
            return HrErrors.InvalidStageTransition;
        }

        var change = new CandidateStageChange(Id, Revision + 1, Stage, target, audit, at);
        Stage = target;
        Revision++;
        HiredEmployeeId = employeeId ?? HiredEmployeeId;
        return change;
    }
}
