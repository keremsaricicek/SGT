using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Application.Ports;

public sealed record ShiftPageRequest(EmployeeId? EmployeeId, DateTimeOffset From, DateTimeOffset To, DateTimeOffset? AfterStart, Guid? AfterId, int Take);

public interface IShiftRepository
{
    Task<ShiftAssignment?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(ShiftAssignment shift);

    void SaveCancel(ShiftAssignment shift);

    /// <summary>İptal edilmemiş, [from, to) ile kesişen vardiya var mı (SQL'de).</summary>
    Task<bool> HasOverlap(TenantId tenantId, EmployeeId employeeId, DateTimeOffset from, DateTimeOffset to, Guid? except, CancellationToken ct);

    /// <summary>Başlangıca göre artan, imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<ShiftAssignment>> List(TenantId tenantId, ShiftPageRequest page, CancellationToken ct);
}

public interface IStaffCardRepository
{
    Task<StaffCard?> ActiveFor(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    /// <summary>Kartın (aktif) sahibi; yoksa null. Kör indeksle aranır, şifre çözülmez.</summary>
    Task<EmployeeId?> ActiveOwner(TenantId tenantId, StaffCardNumber number, CancellationToken ct);

    void Add(StaffCard card);

    void SaveCancel(StaffCard card);
}

/// <summary>Okuyucudan gelen kart. Vendor/protokol ayrıntısı adaptörde kalır; kart değeri loglanmaz.</summary>
public sealed record StaffCardReading(string CardNumber);

/// <summary>Personel kartı okuyucu portu; cihaz bağımsızdır (marka belli olunca adaptör eklenir). Adaptörler Infrastructure'dadır.</summary>
public interface IStaffCardReader
{
    Task<Result<StaffCardReading>> Read(string terminal, CancellationToken ct);
}

public sealed record AttendancePageRequest(EmployeeId? EmployeeId, DateTimeOffset From, DateTimeOffset To, DateTimeOffset? AfterAt, Guid? AfterId, int Take);

public interface IAttendanceRepository
{
    Task<AttendanceRecord?> Last(TenantId tenantId, EmployeeId employeeId, CancellationToken ct);

    Task<AttendanceRecord?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(AttendanceRecord record);

    /// <summary>Zamana göre artan, imleçli; Take+1 satır döner; filtre SQL'de.</summary>
    Task<IReadOnlyList<AttendanceRecord>> List(TenantId tenantId, AttendancePageRequest page, CancellationToken ct);
}

public sealed record LeavePageRequest(DecisionStatus? Status, EmployeeId? EmployeeId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface ILeaveRepository
{
    Task<LeaveRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(LeaveRequest request);

    void SaveDecision(LeaveRequest request);

    /// <summary>Bekleyen veya onaylı, tarihleri kesişen izin var mı (SQL'de).</summary>
    Task<bool> HasOverlap(TenantId tenantId, EmployeeId employeeId, DateOnly start, DateOnly end, Guid? except, CancellationToken ct);

    Task<IReadOnlyList<LeaveRequest>> List(TenantId tenantId, LeavePageRequest page, CancellationToken ct);
}

public sealed record OvertimePageRequest(DecisionStatus? Status, EmployeeId? EmployeeId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public interface IOvertimeRepository
{
    Task<OvertimeRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    void Add(OvertimeRequest request);

    void SaveDecision(OvertimeRequest request);

    /// <summary>Aynı gün için bekleyen/onaylı talep var mı.</summary>
    Task<bool> ExistsActive(TenantId tenantId, EmployeeId employeeId, DateOnly workDate, Guid? except, CancellationToken ct);

    Task<IReadOnlyList<OvertimeRequest>> List(TenantId tenantId, OvertimePageRequest page, CancellationToken ct);
}
