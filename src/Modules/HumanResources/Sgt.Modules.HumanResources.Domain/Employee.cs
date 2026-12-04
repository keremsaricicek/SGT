using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Personel kaydı (Spec 037). Durum yalnızca davranış metoduyla değişir; para/ücret sözleşmededir.</summary>
public sealed class Employee
{
    private Employee(
        EmployeeId id, TenantId tenantId, EmployeeNumber number, EmployeeDetails details, DateOnly hireDate, EmployeeStatus status,
        DateOnly? terminationDate, Guid? linkedPlayerId, AuditContext createdAudit, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Number = number;
        Details = details;
        HireDate = hireDate;
        Status = status;
        TerminationDate = terminationDate;
        LinkedPlayerId = linkedPlayerId;
        CreatedAudit = createdAudit;
        CreatedAt = createdAt;
    }

    public EmployeeId Id { get; }

    public TenantId TenantId { get; }

    public EmployeeNumber Number { get; }

    public EmployeeDetails Details { get; private set; }

    public DateOnly HireDate { get; }

    public EmployeeStatus Status { get; private set; }

    public DateOnly? TerminationDate { get; private set; }

    /// <summary>Personel aynı zamanda oyuncuysa CasinoPlayer oyuncu kimliği (Spec 040 oyun yasağı eşlemesi).</summary>
    public Guid? LinkedPlayerId { get; private set; }

    public AuditContext CreatedAudit { get; }

    public DateTimeOffset CreatedAt { get; }

    public bool IsActive => Status == EmployeeStatus.Active;

    public static Result<Employee> Hire(
        EmployeeId id, TenantId tenantId, EmployeeNumber number, EmployeeDetails normalized, DateOnly hireDate, DateOnly today, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        ArgumentNullException.ThrowIfNull(audit);
        if (hireDate.Year < 1990 || hireDate > today.AddYears(1) || hireDate < normalized.BirthDate.AddYears(EmployeeDetails.MinimumAge))
        {
            return HrErrors.InvalidDate;
        }

        return new Employee(id, tenantId, number, normalized, hireDate, EmployeeStatus.Active, null, null, audit, at);
    }

    public static Employee Restore(
        EmployeeId id, TenantId tenantId, EmployeeNumber number, EmployeeDetails details, DateOnly hireDate, EmployeeStatus status,
        DateOnly? terminationDate, Guid? linkedPlayerId, AuditContext createdAudit, DateTimeOffset createdAt) =>
        new(id, tenantId, number, details, hireDate, status, terminationDate, linkedPlayerId, createdAudit, createdAt);

    public Result EnsureActive() => IsActive ? Result.Success() : HrErrors.EmployeeTerminated;

    public Result UpdateDetails(EmployeeDetails normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        var active = EnsureActive();
        if (active.IsFailure)
        {
            return active;
        }

        Details = normalized;
        return Result.Success();
    }

    public Result Terminate(DateOnly date)
    {
        if (!IsActive)
        {
            return HrErrors.AlreadyTerminated;
        }

        if (date < HireDate)
        {
            return HrErrors.InvalidDate;
        }

        Status = EmployeeStatus.Terminated;
        TerminationDate = date;
        return Result.Success();
    }

    /// <summary>Personeli oyuncu kaydıyla eşler (veya <c>null</c> ile çözer); oyun yasağı bu eşleşmeyle işler.</summary>
    public void LinkPlayer(Guid? playerId) => LinkedPlayerId = playerId;
}
