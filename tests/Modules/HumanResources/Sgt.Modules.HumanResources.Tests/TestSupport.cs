using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

internal static class T
{
    public static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000d1"));
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 12, 4);

    public static AuditContext Audit(UserId? actor = null) => new(actor ?? UserId.New(), "IK-1", ReasonCode.Of("HR"), Guid.NewGuid());

    public static EmployeeDetails Details(string doc = "A1234567") =>
        new("Deniz", "Örnek", new DateOnly(1990, 5, 17), "TR", IdentityDocumentType.NationalId, doc, "+905550000000");
}

internal sealed class FixedClock : IClock
{
    public DateTimeOffset UtcNow => T.Now;
}

internal sealed class FakeUnitOfWork : IHrUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeOutbox : IHrOutbox
{
    public List<IIntegrationEvent> Events { get; } = [];

    public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
}

internal sealed class OpenGuard : IHiringGuard
{
    public Result Result { get; set; } = Result.Success();

    public Task<Result> CanHire(TenantId tenantId, IdentityDocumentType type, string documentNumber, CancellationToken ct) => Task.FromResult(Result);
}

internal sealed class FakeEmployees : IEmployeeRepository
{
    private readonly Dictionary<Guid, Employee> _employees = [];
    private readonly List<EmploymentContract> _contracts = [];
    private long _seq;

    public Task<Employee?> Get(TenantId tenantId, EmployeeId id, CancellationToken ct) => Task.FromResult(_employees.GetValueOrDefault(id.Value));

    public void Add(Employee employee) => _employees[employee.Id.Value] = employee;

    public void Save(Employee employee) => _employees[employee.Id.Value] = employee;

    public Task<long> NextSequence(TenantId tenantId, CancellationToken ct) => Task.FromResult(++_seq);

    public Task<bool> DocumentInUse(TenantId tenantId, IdentityDocumentType type, string documentNumber, EmployeeId? except, CancellationToken ct) =>
        Task.FromResult(_employees.Values.Any(e => e.Id != except && e.Details.DocumentType == type && e.Details.DocumentNumber == documentNumber));

    public Task<IReadOnlyList<EmployeeSummary>> List(TenantId tenantId, EmployeePageRequest page, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmployeeSummary>>(_employees.Values.OrderBy(e => e.Number.Value)
            .Select((e, i) => new EmployeeSummary(e.Id.Value, e.Number.Value, e.Details.FirstName, e.Details.LastName, e.Status, i + 1)).Take(page.Take).ToList());

    public Task<IReadOnlyList<EmployeeSummary>> Lookup(TenantId tenantId, string? term, long? afterSequence, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmployeeSummary>>(_employees.Values.Where(e => e.IsActive).OrderBy(e => e.Number.Value)
            .Select((e, i) => new EmployeeSummary(e.Id.Value, e.Number.Value, e.Details.FirstName, e.Details.LastName, e.Status, i + 1))
            .Where(r => (afterSequence is null || r.Sequence > afterSequence)
                && (string.IsNullOrEmpty(term) || r.FirstName.StartsWith(term, StringComparison.OrdinalIgnoreCase) || r.LastName.StartsWith(term, StringComparison.OrdinalIgnoreCase)
                    || r.Number.StartsWith(term, StringComparison.OrdinalIgnoreCase)))
            .Take(take).ToList());

    public Task<IReadOnlyDictionary<EmployeeId, string>> ActiveNumbers(TenantId tenantId, IReadOnlyCollection<EmployeeId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<EmployeeId, string>>(_employees.Values.Where(e => ids.Contains(e.Id) && e.IsActive).ToDictionary(e => e.Id, e => e.Number.Value));

    public Task<bool> PlayerLinkedElsewhere(TenantId tenantId, Guid playerId, EmployeeId except, CancellationToken ct) =>
        Task.FromResult(_employees.Values.Any(e => e.LinkedPlayerId == playerId && e.Id != except));

    public void AddContract(EmploymentContract contract) => _contracts.Add(contract);

    public Task<IReadOnlyList<EmploymentContract>> Contracts(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmploymentContract>>(_contracts.Where(c => c.EmployeeId == employeeId).OrderByDescending(c => c.StartDate).Take(take).ToList());

    public Task<EmploymentContract?> FirstContract(TenantId tenantId, EmployeeId employeeId, CancellationToken ct) =>
        Task.FromResult(_contracts.Where(c => c.EmployeeId == employeeId).OrderBy(c => c.CreatedAt).FirstOrDefault());

    public Task<EmploymentContract?> CurrentContract(TenantId tenantId, EmployeeId employeeId, DateOnly today, CancellationToken ct) =>
        Task.FromResult(_contracts.Where(c => c.EmployeeId == employeeId && c.StartDate <= today && (c.EndDate is null || c.EndDate >= today)).OrderByDescending(c => c.StartDate).FirstOrDefault());

    public int Count => _employees.Count;
}

internal sealed class FakeCredentials : ICredentialRepository
{
    private readonly List<(Credential Credential, string Number)> _items = [];
    private readonly HashSet<(Guid, int)> _warnings = [];

    public void Seed(Credential credential, string number) => _items.Add((credential, number));

    public void Add(Credential credential) => _items.Add((credential, "E000001"));

    public Task<Credential?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(_items.Select(i => i.Credential).FirstOrDefault(c => c.Id == id));

    public Task<IReadOnlyList<Credential>> List(TenantId tenantId, EmployeeId employeeId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Credential>>(_items.Select(i => i.Credential).Where(c => c.EmployeeId == employeeId).Take(take).ToList());

    public Task<IReadOnlyList<ExpiringCredential>> ExpiringCurrent(TenantId tenantId, DateOnly upTo, Guid? afterId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ExpiringCredential>>(_items
            .Where(i => i.Credential.ExpiresOn <= upTo && (afterId is null || i.Credential.Id.CompareTo(afterId.Value) > 0))
            .Where(i => !_items.Any(o => o.Credential.EmployeeId == i.Credential.EmployeeId && o.Credential.Kind == i.Credential.Kind && o.Credential.ExpiresOn > i.Credential.ExpiresOn))
            .OrderBy(i => i.Credential.Id).Take(take).Select(i => new ExpiringCredential(i.Credential, i.Number)).ToList());

    public Task<IReadOnlySet<(Guid CredentialId, int Threshold)>> WarningsSent(TenantId tenantId, IReadOnlyCollection<Guid> credentialIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<(Guid CredentialId, int Threshold)>>(_warnings.Where(w => credentialIds.Contains(w.Item1)).ToHashSet());

    public void AddWarning(TenantId tenantId, Guid credentialId, int threshold, Guid eventId, DateTimeOffset at) => _warnings.Add((credentialId, threshold));
}
