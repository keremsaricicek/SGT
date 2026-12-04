using Sgt.BuildingBlocks;

namespace Sgt.Modules.HumanResources.Domain;

/// <summary>Sözleşme/pozisyon kaydı. Append-only: yeni sözleşme eskisini değiştirmez; güncel olan başlangıcı bugünü geçmeyen en yenisidir.</summary>
public sealed class EmploymentContract
{
    private EmploymentContract(
        Guid id, TenantId tenantId, EmployeeId employeeId, string position, string department, ContractKind kind,
        DateOnly startDate, DateOnly? endDate, string currency, decimal monthlyGross, AuditContext audit, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Position = position;
        Department = department;
        Kind = kind;
        StartDate = startDate;
        EndDate = endDate;
        Currency = currency;
        MonthlyGross = monthlyGross;
        Audit = audit;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public string Position { get; }

    public string Department { get; }

    public ContractKind Kind { get; }

    public DateOnly StartDate { get; }

    public DateOnly? EndDate { get; }

    public string Currency { get; }

    public decimal MonthlyGross { get; }

    public AuditContext Audit { get; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<EmploymentContract> Create(
        Guid id, Employee employee, string? position, string? department, ContractKind kind, DateOnly startDate, DateOnly? endDate,
        string? currency, decimal monthlyGross, AuditContext audit, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(audit);
        var active = employee.EnsureActive();
        if (active.IsFailure)
        {
            return active.Error;
        }

        var pos = position?.Trim() ?? string.Empty;
        var dep = department?.Trim() ?? string.Empty;
        if (pos.Length is 0 or > 100 || dep.Length is 0 or > 100)
        {
            return HrErrors.InvalidPosition;
        }

        if (!Enum.IsDefined(kind))
        {
            return HrErrors.InvalidContractKind;
        }

        if (startDate < employee.HireDate || (endDate is { } end && end < startDate))
        {
            return HrErrors.InvalidContractPeriod;
        }

        var cur = currency?.Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(cur))
        {
            return HrErrors.UnsupportedCurrency;
        }

        if (monthlyGross <= 0 || decimal.Round(monthlyGross, 2) != monthlyGross || monthlyGross > 99_999_999m)
        {
            return HrErrors.InvalidAmount;
        }

        return new EmploymentContract(id, employee.TenantId, employee.Id, pos, dep, kind, startDate, endDate, cur!, monthlyGross, audit, at);
    }

    public static EmploymentContract Restore(
        Guid id, TenantId tenantId, EmployeeId employeeId, string position, string department, ContractKind kind,
        DateOnly startDate, DateOnly? endDate, string currency, decimal monthlyGross, AuditContext audit, DateTimeOffset createdAt) =>
        new(id, tenantId, employeeId, position, department, kind, startDate, endDate, currency, monthlyGross, audit, createdAt);

    public bool IsSameAs(string position, string department, ContractKind kind, DateOnly startDate, DateOnly? endDate, string currency, decimal monthlyGross) =>
        Position == position.Trim() && Department == department.Trim() && Kind == kind && StartDate == startDate && EndDate == endDate
        && string.Equals(Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase) && MonthlyGross == monthlyGross;
}
