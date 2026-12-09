using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Infrastructure.Persistence;

internal sealed class ShiftRepository(HrDbContext db) : IShiftRepository
{
    private readonly Dictionary<Guid, ShiftRow> _tracked = [];

    public async Task<ShiftAssignment?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Shifts.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(ShiftAssignment s)
    {
        var row = new ShiftRow
        {
            TenantId = s.TenantId.Value, Id = s.Id, EmployeeId = s.EmployeeId.Value, StartsAt = s.StartsAt, EndsAt = s.EndsAt, Area = s.Area,
            Status = s.Status.ToString(), CreatedAt = s.CreatedAt,
        };
        AuditMapping.Copy(s.Audit, row);
        db.Shifts.Add(row);
    }

    public void SaveCancel(ShiftAssignment shift) => _tracked[shift.Id].Status = shift.Status.ToString();

    public Task<bool> HasOverlap(TenantId tenantId, EmployeeId employeeId, DateTimeOffset from, DateTimeOffset to, Guid? except, CancellationToken ct) =>
        db.Shifts.AsNoTracking().AnyAsync(
            r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.Status == "Planned" && r.StartsAt < to && r.EndsAt > from && (except == null || r.Id != except), ct);

    public async Task<IReadOnlyList<ShiftAssignment>> List(TenantId tenantId, ShiftPageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var (from, to) = (page.From, page.To);
        var query = db.Shifts.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.StartsAt >= from && r.StartsAt < to);
        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.AfterStart is { } at && page.AfterId is { } id)
        {
            query = query.Where(r => r.StartsAt > at || (r.StartsAt == at && r.Id.CompareTo(id) > 0));
        }

        return (await query.OrderBy(r => r.StartsAt).ThenBy(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static ShiftAssignment ToDomain(ShiftRow r) =>
        ShiftAssignment.Restore(r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.StartsAt, r.EndsAt, r.Area, Enum.Parse<ShiftStatus>(r.Status), AuditMapping.ToAudit(r), r.CreatedAt);
}

internal sealed class StaffCardRepository(HrDbContext db, IPersonalDataProtector protector) : IStaffCardRepository
{
    private readonly Dictionary<Guid, StaffCardRow> _tracked = [];

    public async Task<StaffCard?> ActiveFor(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        var row = await db.StaffCards.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.IsActive, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return StaffCard.Restore(
            row.Id, tenantId, employeeId, StaffCardNumber.Parse(protector.Unprotect(row.CardEncrypted)).Value, row.IsActive, AuditMapping.ToAudit(row), row.IssuedAt);
    }

    public async Task<EmployeeId?> ActiveOwner(TenantId tenantId, StaffCardNumber number, CancellationToken ct)
    {
        var blind = protector.BlindIndex(number.Value);
        var owner = await db.StaffCards.AsNoTracking()
            .Where(r => r.TenantId == tenantId.Value && r.CardBlindIndex == blind && r.IsActive)
            .Select(r => (Guid?)r.EmployeeId).FirstOrDefaultAsync(ct);
        return owner is { } id ? new EmployeeId(id) : null;
    }

    public void Add(StaffCard c)
    {
        var row = new StaffCardRow
        {
            TenantId = c.TenantId.Value, Id = c.Id, EmployeeId = c.EmployeeId.Value, CardEncrypted = protector.Protect(c.Number.Value),
            CardBlindIndex = protector.BlindIndex(c.Number.Value), IsActive = c.IsActive, IssuedAt = c.IssuedAt,
        };
        AuditMapping.Copy(c.Audit, row);
        db.StaffCards.Add(row);
    }

    public void SaveCancel(StaffCard card) => _tracked[card.Id].IsActive = card.IsActive;
}

internal sealed class AttendanceRepository(HrDbContext db) : IAttendanceRepository
{
    public async Task<AttendanceRecord?> Last(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
    {
        var row = await db.Attendance.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value).OrderByDescending(r => r.Seq).FirstOrDefaultAsync(ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<AttendanceRecord?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Attendance.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(AttendanceRecord a)
    {
        var row = new AttendanceRow
        {
            TenantId = a.TenantId.Value, Id = a.Id, EmployeeId = a.EmployeeId.Value, Seq = a.Seq, Direction = a.Direction.ToString(), At = a.At, Source = a.Source.ToString(),
        };
        AuditMapping.Copy(a.Audit, row);
        db.Attendance.Add(row);
    }

    public async Task<IReadOnlyList<AttendanceRecord>> List(TenantId tenantId, AttendancePageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var (from, to) = (page.From, page.To);
        var query = db.Attendance.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.At >= from && r.At < to);
        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.AfterAt is { } at && page.AfterId is { } id)
        {
            query = query.Where(r => r.At > at || (r.At == at && r.Id.CompareTo(id) > 0));
        }

        return (await query.OrderBy(r => r.At).ThenBy(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static AttendanceRecord ToDomain(AttendanceRow r) =>
        AttendanceRecord.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.Seq, Enum.Parse<AttendanceDirection>(r.Direction), r.At, Enum.Parse<AttendanceSource>(r.Source), AuditMapping.ToAudit(r));
}

internal sealed class LeaveRepository(HrDbContext db) : ILeaveRepository
{
    private readonly Dictionary<Guid, LeaveRow> _tracked = [];

    public async Task<LeaveRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Leaves.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(LeaveRequest r)
    {
        var row = new LeaveRow
        {
            TenantId = r.TenantId.Value, Id = r.Id, EmployeeId = r.EmployeeId.Value, Kind = r.Kind.ToString(), StartDate = r.StartDate, EndDate = r.EndDate, RequestedAt = r.RequestedAt,
        };
        AuditMapping.Copy(r.RequestAudit, row);
        AuditMapping.CopyDecision(r.Decision, r.DecisionAudit, row);
        db.Leaves.Add(row);
    }

    public void SaveDecision(LeaveRequest r) => AuditMapping.CopyDecision(r.Decision, r.DecisionAudit, _tracked[r.Id]);

    public Task<bool> HasOverlap(TenantId tenantId, EmployeeId employeeId, DateOnly start, DateOnly end, Guid? except, CancellationToken ct) =>
        db.Leaves.AsNoTracking().AnyAsync(
            r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && (r.Status == "Pending" || r.Status == "Approved")
                && r.StartDate <= end && r.EndDate >= start && (except == null || r.Id != except), ct);

    public async Task<IReadOnlyList<LeaveRequest>> List(TenantId tenantId, LeavePageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Leaves.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static LeaveRequest ToDomain(LeaveRow r) =>
        LeaveRequest.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), Enum.Parse<LeaveKind>(r.Kind), r.StartDate, r.EndDate,
            AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}

internal sealed class OvertimeRepository(HrDbContext db) : IOvertimeRepository
{
    private readonly Dictionary<Guid, OvertimeRow> _tracked = [];

    public async Task<OvertimeRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Overtime.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        _tracked[row.Id] = row;
        return ToDomain(row);
    }

    public void Add(OvertimeRequest r)
    {
        var row = new OvertimeRow
        {
            TenantId = r.TenantId.Value, Id = r.Id, EmployeeId = r.EmployeeId.Value, WorkDate = r.WorkDate, Minutes = r.Minutes, RequestedAt = r.RequestedAt,
        };
        AuditMapping.Copy(r.RequestAudit, row);
        AuditMapping.CopyDecision(r.Decision, r.DecisionAudit, row);
        db.Overtime.Add(row);
    }

    public void SaveDecision(OvertimeRequest r) => AuditMapping.CopyDecision(r.Decision, r.DecisionAudit, _tracked[r.Id]);

    public Task<bool> ExistsActive(TenantId tenantId, EmployeeId employeeId, DateOnly workDate, Guid? except, CancellationToken ct) =>
        db.Overtime.AsNoTracking().AnyAsync(
            r => r.TenantId == tenantId.Value && r.EmployeeId == employeeId.Value && r.WorkDate == workDate && (r.Status == "Pending" || r.Status == "Approved") && (except == null || r.Id != except), ct);

    public async Task<IReadOnlyList<OvertimeRequest>> List(TenantId tenantId, OvertimePageRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Overtime.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (page.Status is { } status)
        {
            var name = status.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (page.EmployeeId is { } employee)
        {
            query = query.Where(r => r.EmployeeId == employee.Value);
        }

        if (page.BeforeAt is { } at && page.BeforeId is { } id)
        {
            query = query.Where(r => r.RequestedAt < at || (r.RequestedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).Take(page.Take).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static OvertimeRequest ToDomain(OvertimeRow r) =>
        OvertimeRequest.Restore(
            r.Id, new TenantId(r.TenantId), new EmployeeId(r.EmployeeId), r.WorkDate, r.Minutes, AuditMapping.ToAudit(r), r.RequestedAt, AuditMapping.FourEyes(r), AuditMapping.Decision(r));
}
