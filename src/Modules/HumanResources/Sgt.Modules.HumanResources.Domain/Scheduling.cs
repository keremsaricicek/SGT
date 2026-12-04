using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

public enum ShiftStatus
{
    Planned,
    Cancelled,
}

/// <summary>Vardiya ataması (Spec 038 KK1). Zamanlar UTC'dir; çakışma denetimi depoda (SQL) yapılır.</summary>
public sealed class ShiftAssignment
{
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(16);

    private ShiftAssignment(
        Guid id, TenantId tenantId, EmployeeId employeeId, DateTimeOffset startsAt, DateTimeOffset endsAt, string area, ShiftStatus status,
        AuditContext audit, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        StartsAt = startsAt;
        EndsAt = endsAt;
        Area = area;
        Status = status;
        Audit = audit;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public DateTimeOffset StartsAt { get; }

    public DateTimeOffset EndsAt { get; }

    public string Area { get; }

    public ShiftStatus Status { get; private set; }

    public AuditContext Audit { get; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<ShiftAssignment> Plan(
        Guid id, Employee employee, DateTimeOffset startsAt, DateTimeOffset endsAt, string? area, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var label = area?.Trim() ?? string.Empty;
        var duration = endsAt - startsAt;
        if (duration < MinDuration || duration > MaxDuration || label.Length is 0 or > 60)
        {
            return HrErrors.InvalidShift;
        }

        return new ShiftAssignment(id, employee.TenantId, employee.Id, startsAt.ToUniversalTime(), endsAt.ToUniversalTime(), label, ShiftStatus.Planned, audit, at);
    }

    public static ShiftAssignment Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, DateTimeOffset startsAt, DateTimeOffset endsAt, string area, ShiftStatus status,
        AuditContext audit, DateTimeOffset createdAt) =>
        new(id, tenantId, employeeId, startsAt, endsAt, area, status, audit, createdAt);

    public bool IsSameAs(EmployeeId employeeId, DateTimeOffset startsAt, DateTimeOffset endsAt, string area) =>
        EmployeeId == employeeId && StartsAt == startsAt.ToUniversalTime() && EndsAt == endsAt.ToUniversalTime() && Area == area.Trim();

    public Result Cancel()
    {
        if (Status == ShiftStatus.Cancelled)
        {
            return HrErrors.ShiftCancelled;
        }

        Status = ShiftStatus.Cancelled;
        return Result.Success();
    }
}

/// <summary>Personel kartı numarası: 4–20 harf/rakam, büyük harfe çevrilir. Kişisel veri sayılır (şifreli saklanır, loglanmaz).</summary>
public sealed record StaffCardNumber
{
    private StaffCardNumber(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<StaffCardNumber> Parse(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToUpperInvariant();
        return normalized.Length is >= 4 and <= 20 && normalized.All(char.IsAsciiLetterOrDigit)
            ? new StaffCardNumber(normalized)
            : HrErrors.InvalidCardNumber;
    }

    public override string ToString() => "****";
}

/// <summary>Personel kartı. Aktif personelde tek aktif kart; iptal edilen kart tekrar açılmaz (yeni kart verilir).</summary>
public sealed class StaffCard
{
    private StaffCard(Guid id, TenantId tenantId, EmployeeId employeeId, StaffCardNumber number, bool isActive, AuditContext audit, DateTimeOffset issuedAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Number = number;
        IsActive = isActive;
        Audit = audit;
        IssuedAt = issuedAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public StaffCardNumber Number { get; }

    public bool IsActive { get; private set; }

    public AuditContext Audit { get; }

    public DateTimeOffset IssuedAt { get; }

    public static Result<StaffCard> Issue(Guid id, Employee employee, StaffCardNumber number, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(number);
        var active = employee.EnsureActive();
        return active.IsFailure ? active.Error : new StaffCard(id, employee.TenantId, employee.Id, number, true, audit, at);
    }

    public static StaffCard Restore(Guid id, TenantId tenantId, EmployeeId employeeId, StaffCardNumber number, bool isActive, AuditContext audit, DateTimeOffset issuedAt) =>
        new(id, tenantId, employeeId, number, isActive, audit, issuedAt);

    public void Cancel() => IsActive = false;
}

public enum AttendanceDirection
{
    In,
    Out,
}

public enum AttendanceSource
{
    Card,
    Manual,
}

/// <summary>
/// Giriş/çıkış kaydı (Spec 038 KK3-KK5). Append-only. Seq personel başına 1'den artar; tek = giriş, çift = çıkış
/// (DB'de CHECK + UNIQUE(tenant, personel, seq) yarışta sırayı korur).
/// </summary>
public sealed class AttendanceRecord
{
    private AttendanceRecord(
        Guid id, TenantId tenantId, EmployeeId employeeId, long seq, AttendanceDirection direction, DateTimeOffset at, AttendanceSource source, AuditContext audit)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Seq = seq;
        Direction = direction;
        At = at;
        Source = source;
        Audit = audit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public long Seq { get; }

    public AttendanceDirection Direction { get; }

    public DateTimeOffset At { get; }

    public AttendanceSource Source { get; }

    public AuditContext Audit { get; }

    /// <summary>Son kayda göre bir sonraki yön: ilk kayıt giriştir, sonra sırayla.</summary>
    public static AttendanceDirection NextDirection(AttendanceRecord? last) =>
        last is null || last.Direction == AttendanceDirection.Out ? AttendanceDirection.In : AttendanceDirection.Out;

    public static Result<AttendanceRecord> Create(
        Guid id, Employee employee, AttendanceRecord? last, AttendanceDirection direction, DateTimeOffset at, AttendanceSource source, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(employee);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        if (!Enum.IsDefined(direction) || direction != NextDirection(last))
        {
            return HrErrors.InvalidDirection;
        }

        if ((last is not null && at < last.At) || at > now.AddMinutes(5))
        {
            return HrErrors.AttendanceInPast;
        }

        return new AttendanceRecord(id, employee.TenantId, employee.Id, (last?.Seq ?? 0) + 1, direction, at.ToUniversalTime(), source, audit);
    }

    public static AttendanceRecord Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, long seq, AttendanceDirection direction, DateTimeOffset at, AttendanceSource source, AuditContext audit) =>
        new(id, tenantId, employeeId, seq, direction, at, source, audit);
}

public enum LeaveKind
{
    Annual,
    Sick,
    Unpaid,
    Other,
}

/// <summary>İzin/rapor talebi (Spec 038 KK6). Dört göz; sağlık verisi (tanı vb.) yazılmaz, yalnız tür ve tarih tutulur.</summary>
public sealed class LeaveRequest : DecisionRecord
{
    private LeaveRequest(
        Guid id, TenantId tenantId, EmployeeId employeeId, LeaveKind kind, DateOnly startDate, DateOnly endDate,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        EmployeeId = employeeId;
        Kind = kind;
        StartDate = startDate;
        EndDate = endDate;
    }

    public EmployeeId EmployeeId { get; }

    public LeaveKind Kind { get; }

    public DateOnly StartDate { get; }

    public DateOnly EndDate { get; }

    public static Result<LeaveRequest> Open(Guid id, Employee employee, LeaveKind kind, DateOnly startDate, DateOnly endDate, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        if (!Enum.IsDefined(kind) || endDate < startDate || endDate.DayNumber - startDate.DayNumber > 365 || startDate.Year < 2000)
        {
            return HrErrors.InvalidLeave;
        }

        return new LeaveRequest(id, employee.TenantId, employee.Id, kind, startDate, endDate, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static LeaveRequest Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, LeaveKind kind, DateOnly startDate, DateOnly endDate,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, employeeId, kind, startDate, endDate, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameAs(EmployeeId employeeId, LeaveKind kind, DateOnly startDate, DateOnly endDate) =>
        EmployeeId == employeeId && Kind == kind && StartDate == startDate && EndDate == endDate;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}

/// <summary>Fazla mesai talebi (Spec 038 KK7). Dört göz; onaylı dakikalar bordroya girer.</summary>
public sealed class OvertimeRequest : DecisionRecord
{
    public const int MaxMinutes = 720;

    private OvertimeRequest(
        Guid id, TenantId tenantId, EmployeeId employeeId, DateOnly workDate, int minutes,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit)
        : base(id, tenantId, requestAudit, requestedAt, decision, decisionAudit)
    {
        EmployeeId = employeeId;
        WorkDate = workDate;
        Minutes = minutes;
    }

    public EmployeeId EmployeeId { get; }

    public DateOnly WorkDate { get; }

    public int Minutes { get; }

    public static Result<OvertimeRequest> Open(Guid id, Employee employee, DateOnly workDate, int minutes, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        if (minutes is < 1 or > MaxMinutes || workDate > today || workDate < employee.HireDate)
        {
            return HrErrors.InvalidOvertime;
        }

        return new OvertimeRequest(id, employee.TenantId, employee.Id, workDate, minutes, audit, at, FourEyesDecision.Request(audit.Actor), null);
    }

    public static OvertimeRequest Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, DateOnly workDate, int minutes,
        AuditContext requestAudit, DateTimeOffset requestedAt, FourEyesDecision decision, AuditContext? decisionAudit) =>
        new(id, tenantId, employeeId, workDate, minutes, requestAudit, requestedAt, decision, decisionAudit);

    public bool IsSameAs(EmployeeId employeeId, DateOnly workDate, int minutes) => EmployeeId == employeeId && WorkDate == workDate && Minutes == minutes;

    public Result Decide(bool approve, AuditContext audit, DateTimeOffset at) => DecideCore(approve, audit, at);
}
