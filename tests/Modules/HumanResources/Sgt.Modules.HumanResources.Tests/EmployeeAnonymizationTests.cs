using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Employees;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

/// <summary>Spec 054 KK2: personel anonimleştirme; yasal asgari saklama süresi dolmadan yapılmaz, dört göz, kimlik/numara kalır.</summary>
public sealed class EmployeeAnonymizationTests
{
    private sealed class FakeRequests : IEmployeeAnonymizationRepository
    {
        public Dictionary<Guid, EmployeeAnonymization> Items { get; } = [];

        public Task<EmployeeAnonymization?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

        public Task<bool> HasPending(TenantId tenantId, EmployeeId employeeId, CancellationToken ct) =>
            Task.FromResult(Items.Values.Any(r => r.EmployeeId == employeeId && r.Status == DecisionStatus.Pending));

        public void Add(EmployeeAnonymization request) => Items[request.Id] = request;

        public void SaveDecision(EmployeeAnonymization request) => Items[request.Id] = request;

        public Task<IReadOnlyList<EmployeeAnonymization>> ListForEmployee(TenantId tenantId, EmployeeId employeeId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<EmployeeAnonymization>>(Items.Values.Where(r => r.EmployeeId == employeeId).ToList());
    }

    private sealed class FakeEraser : IEmployeeDataEraser
    {
        public List<EmployeeId> Scheduled { get; } = [];

        public Task<IReadOnlyList<string>> Schedule(TenantId tenantId, EmployeeId employeeId, CancellationToken ct)
        {
            Scheduled.Add(employeeId);
            return Task.FromResult<IReadOnlyList<string>>(["doc-key-1"]);
        }
    }

    private sealed class FakeStore : IEmployeeDocumentStore
    {
        public List<string> Deleted { get; } = [];

        public Task Save(string key, byte[] encryptedContent, CancellationToken ct) => Task.CompletedTask;

        public Task<byte[]?> Read(string key, CancellationToken ct) => Task.FromResult<byte[]?>(null);

        public Task Delete(string key, CancellationToken ct)
        {
            Deleted.Add(key);
            return Task.CompletedTask;
        }
    }

    private readonly FakeEraser _eraser = new();
    private readonly FakeStore _store = new();
    private readonly FakeEmployees _employees = new();
    private readonly FakeRequests _requests = new();
    private readonly FakeOutbox _outbox = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FixedClock _clock = new();

    private Employee Terminated(DateOnly? on = null, bool terminate = true, DateTimeOffset? recordedAt = null)
    {
        var details = T.Details().Normalize(T.Today).Value;
        var id = new EmployeeId(Guid.NewGuid());
        var hired = Employee.Hire(id, T.Tenant, EmployeeNumber.FromSequence(1), details, new DateOnly(2010, 1, 1), T.Today, T.Audit(), T.Now).Value;
        var employee = terminate
            ? Employee.Restore(id, T.Tenant, hired.Number, details, hired.HireDate, EmployeeStatus.Terminated, on ?? new DateOnly(2015, 6, 1), null, hired.CreatedAudit, T.Now, null, recordedAt ?? new DateTimeOffset(2015, 6, 2, 9, 0, 0, TimeSpan.Zero))
            : hired;
        _employees.Add(employee);
        return employee;
    }

    private Task<Result<Guid>> Request(Employee e, int? years = 5, Guid? id = null, UserId? actor = null) =>
        new RequestEmployeeAnonymizationHandler(_employees, _requests, new HrRetentionOptions(years), _uow, _clock)
            .Handle(new RequestEmployeeAnonymizationCommand(T.Tenant, e.Id, id ?? Guid.NewGuid(), T.Audit(actor)), default);

    private Task<Result> Decide(Employee e, Guid request, bool approve = true, UserId? actor = null, int? years = 5) =>
        new DecideEmployeeAnonymizationHandler(_employees, _requests, new HrRetentionOptions(years), _eraser, _store, _outbox, _uow, _clock)
            .Handle(new DecideEmployeeAnonymizationCommand(T.Tenant, e.Id, request, approve, T.Audit(actor)), default);

    [Fact]
    public async Task Refused_while_active_unconfigured_or_inside_the_retention_period()
    {
        var active = Terminated(terminate: false);
        var recent = Terminated(new DateOnly(2024, 1, 1));
        var old = Terminated();

        Assert.Equal(HrErrors.AnonymizationNotAllowed, (await Request(active)).Error);
        Assert.Equal(HrErrors.RetentionNotElapsed, (await Request(recent)).Error);
        Assert.Equal(HrErrors.RetentionNotConfigured, (await Request(old, years: null)).Error);
        Assert.True((await Request(old)).IsSuccess);
        Assert.False(old.IsAnonymized);
    }

    [Fact]
    public async Task Retention_starts_at_the_later_of_the_entered_date_and_the_server_recorded_time()
    {
        // Geçmişe tarihli girilen iş sonu (2015) ama sunucuda bugün kaydedildi: süre bugünden başlar.
        var backdated = Terminated(new DateOnly(2015, 1, 1), recordedAt: T.Now);

        Assert.Equal(T.Today, backdated.RetentionStart);
        Assert.Equal(HrErrors.RetentionNotElapsed, (await Request(backdated)).Error);
        Assert.Equal(new DateOnly(2015, 6, 2), Terminated().RetentionStart);
    }

    [Fact]
    public void Termination_rejects_future_and_too_old_dates_and_records_the_server_time()
    {
        Employee Fresh() => Employee.Hire(new EmployeeId(Guid.NewGuid()), T.Tenant, EmployeeNumber.FromSequence(1), T.Details().Normalize(T.Today).Value, new DateOnly(2010, 1, 1), T.Today, T.Audit(), T.Now).Value;

        Assert.Equal(HrErrors.InvalidDate, Fresh().Terminate(T.Today.AddDays(1), T.Today, T.Now).Error);
        Assert.Equal(HrErrors.InvalidDate, Fresh().Terminate(T.Today.AddDays(-(Employee.MaxBackdateDays + 1)), T.Today, T.Now).Error);
        var ok = Fresh();
        Assert.True(ok.Terminate(T.Today.AddDays(-Employee.MaxBackdateDays), T.Today, T.Now).IsSuccess);
        Assert.Equal(T.Now, ok.TerminatedRecordedAt);
    }

    [Fact]
    public async Task Requester_cannot_approve_and_approval_masks_personal_fields_but_keeps_identity_number_and_dates()
    {
        var employee = Terminated();
        var requester = UserId.New();
        var id = (await Request(employee, actor: requester)).Value;
        var number = employee.Number;
        var hired = employee.HireDate;
        var nationality = employee.Details.Nationality;

        var self = await Decide(employee, id, actor: requester);
        Assert.True(self.IsFailure);
        Assert.False(employee.IsAnonymized);

        var approved = await Decide(employee, id);
        var again = await Decide(employee, id);

        Assert.True(approved.IsSuccess);
        Assert.True(again.IsFailure);
        Assert.True(employee.IsAnonymized);
        Assert.Equal("ANON", employee.Details.FirstName);
        Assert.StartsWith("ANON-", employee.Details.LastName, StringComparison.Ordinal);
        Assert.StartsWith("ANON-", employee.Details.DocumentNumber, StringComparison.Ordinal);
        Assert.Null(employee.Details.Phone);
        Assert.Equal(Employee.AnonymousBirthDate, employee.Details.BirthDate);
        Assert.Equal(number, employee.Number);
        Assert.Equal(hired, employee.HireDate);
        Assert.Equal(nationality, employee.Details.Nationality);
        Assert.Contains(_outbox.Events.OfType<Sgt.Modules.HumanResources.Contracts.StaffChangedV1>(), e => e.Change == "EmployeeAnonymized");
        Assert.Equal(HrErrors.AlreadyAnonymized, (await Request(employee)).Error);

        // İlişkili kişisel veri aynı onayda maskelenmek üzere kaydedildi ve belge dosyası işlem sonrası silindi; reddedilen/reddi sonrası değil.
        Assert.Equal([employee.Id], _eraser.Scheduled);
        Assert.Equal(["doc-key-1"], _store.Deleted);
    }

    [Fact]
    public async Task Approval_rechecks_the_period_and_rejection_changes_nothing()
    {
        var employee = Terminated();
        var id = (await Request(employee)).Value;

        var tooLong = await Decide(employee, id, years: 50); // süre yapılandırması sonradan uzatıldı
        var rejected = await Decide(employee, id, approve: false);

        Assert.Equal(HrErrors.RetentionNotElapsed, tooLong.Error);
        Assert.True(rejected.IsSuccess);
        Assert.False(employee.IsAnonymized);
        Assert.Empty(_eraser.Scheduled);
        Assert.Empty(_store.Deleted);
        Assert.True((await Request(employee)).IsSuccess);
    }

    [Fact]
    public async Task Request_is_idempotent_and_one_pending_per_employee()
    {
        var employee = Terminated();
        var id = Guid.NewGuid();

        var first = await Request(employee, id: id);
        var same = await Request(employee, id: id);
        var other = await Request(employee);
        var mismatch = await Request(Terminated(), id: id);

        Assert.Equal(id, same.Value);
        Assert.Equal(first.Value, same.Value);
        Assert.Equal(HrErrors.AnonymizationExists, other.Error);
        Assert.Equal(HrErrors.DuplicateRequestMismatch, mismatch.Error);
    }
}
