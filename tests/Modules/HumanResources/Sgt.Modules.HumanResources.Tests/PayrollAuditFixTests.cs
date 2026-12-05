using Sgt.BuildingBlocks;
using Sgt.Modules.HumanResources.Application.Payroll;
using Sgt.Modules.HumanResources.Application.Ports;
using Sgt.Modules.HumanResources.Contracts;
using Sgt.Modules.HumanResources.Domain;

namespace Sgt.Modules.HumanResources.Tests;

/// <summary>Denetim 2026-12-05 düzeltmeleri: deterministik onay olayları, onayda personel yeniden denetimi, onaylı kalem iptali (dört göz).</summary>
public sealed class PayrollAuditFixTests
{
    private static readonly EmployeeId E1 = new(Guid.Parse("00000000-0000-0000-0000-000000000001"));
    private readonly FakeOutbox _outbox = new();
    private readonly FakeUnitOfWork _uow = new();

    private static PayrollRates NewRates() => PayrollRates.Propose(Guid.NewGuid(), T.Tenant, 1.5m, 10, 10, 10, 200, false, 50, T.Audit(), T.Now).Value;

    private static Employee Hire() => Employee.Hire(E1, T.Tenant, EmployeeNumber.FromSequence(1), T.Details().Normalize(T.Today).Value, new DateOnly(2026, 1, 1), T.Today, T.Audit(), T.Now).Value;

    [Fact]
    public async Task Approving_an_advance_or_tronc_publishes_the_same_event_id_every_time_it_is_derived_from_the_record()
    {
        var employee = Hire();
        var contract = EmploymentContract.Create(Guid.NewGuid(), employee, "Krupiye", "Oyun", ContractKind.Permanent, new DateOnly(2026, 1, 1), null, "TRY", 10_000m, T.Audit(), T.Now).Value;
        var rates = new Rates(NewRates());
        var employees = new FakeEmployees();
        employees.Add(employee);
        employees.AddContract(contract);

        var ids = new List<Guid>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var advances = new Advances();
            var advance = Advance.Open(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), employee, contract, rates.Value, 1_000m, 0m, 2, 2026, 12, T.Today, T.Audit(), T.Now).Value;
            advances.Items[advance.Id] = advance;
            var outbox = new FakeOutbox();
            var handler = new DecideAdvanceHandler(employees, rates, advances, outbox, new FakeUnitOfWork(), new FixedClock());
            Assert.True((await handler.Handle(new DecideAdvanceCommand(T.Tenant, advance.Id, true, T.Audit()), default)).IsSuccess);
            ids.Add(outbox.Events.OfType<StaffAdvanceApprovedV1>().Single().EventId);
        }

        Assert.Equal(ids[0], ids[1]);

        var troncIds = new List<Guid>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var pool = TroncPool.Open(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), T.Tenant, T.Today, "TRY", 100m, [(E1, 1m)], T.Today, T.Audit(), T.Now).Value;
            var pools = new Pools(pool);
            var outbox = new FakeOutbox();
            Assert.True((await new DecideTroncHandler(employees, pools, outbox, new FakeUnitOfWork(), new FixedClock()).Handle(new DecideTroncCommand(T.Tenant, pool.Id, true, T.Audit()), default)).IsSuccess);
            troncIds.Add(outbox.Events.OfType<TroncDistributedV1>().Single().EventId);
        }

        Assert.Equal(troncIds[0], troncIds[1]);
        Assert.NotEqual(ids[0], troncIds[0]);
    }

    [Fact]
    public async Task Approving_a_payroll_run_rechecks_staff_status_and_gross_at_approval_time()
    {
        var rates = NewRates();
        var inputs = new PayrollInputs(rates, [new PayrollEmployeeInput(E1, "E1", "TRY", 10_000m)], [], [], [], []);
        var creator = UserId.New();
        var run = PayrollRun.Create(Guid.NewGuid(), T.Tenant, 2026, 11, T.Today, inputs, T.Audit(creator), T.Now).Value;
        var runs = new Runs(run);
        var repoRates = new Rates(rates);

        async Task<Result> Approve(PayrollInputs fresh) =>
            await new DecidePayrollRunHandler(repoRates, new Reader(fresh), runs, _outbox, _uow, new FixedClock()).Handle(new DecidePayrollRunCommand(T.Tenant, run.Id, true, T.Audit()), default);

        // işten çıkmış: taze girdide personel yok
        Assert.Equal(HrErrors.PayrollStaffChanged, (await Approve(inputs with { Employees = [] })).Error);
        // sözleşme/brüt değişmiş
        Assert.Equal(HrErrors.PayrollStaffChanged, (await Approve(inputs with { Employees = [new PayrollEmployeeInput(E1, "E1", "TRY", 12_000m)] })).Error);
        Assert.Equal(DecisionStatus.Pending, run.Status);
        // değişmemiş: onaylanır
        Assert.True((await Approve(inputs)).IsSuccess);
        Assert.Equal(DecisionStatus.Approved, run.Status);
    }

    [Fact]
    public async Task Cancelling_an_approved_advance_needs_a_second_person_and_stale_requests_are_refused()
    {
        var cancellations = new Cancellations();
        var advanceId = Guid.NewGuid();
        cancellations.Item = new CancellableItem(E1, "TRY", 5_000m, DecisionStatus.Approved, 1_000m, false, false);
        var requester = UserId.New();
        var request = new RequestCancellationHandler(cancellations, _outbox, _uow, new FixedClock());
        var requestId = Guid.NewGuid();

        var created = await request.Handle(new RequestCancellationCommand(T.Tenant, requestId, PayrollItemKind.Advance, advanceId, T.Audit(requester)), default);
        Assert.True(created.IsSuccess);
        Assert.Equal(4_000m, cancellations.Items[requestId].Remaining); // kalan = tutar − tahsil edilen
        // aynı istek tekrarı aynı kayıt; farklı kalemle çakışma
        Assert.Equal(requestId, (await request.Handle(new RequestCancellationCommand(T.Tenant, requestId, PayrollItemKind.Advance, advanceId, T.Audit(requester)), default)).Value);
        Assert.Equal(HrErrors.DuplicateRequestMismatch, (await request.Handle(new RequestCancellationCommand(T.Tenant, requestId, PayrollItemKind.Deduction, advanceId, T.Audit(requester)), default)).Error);

        var decide = new DecideCancellationHandler(cancellations, _outbox, _uow, new FixedClock());
        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideCancellationCommand(T.Tenant, requestId, true, T.Audit(requester)), default)).Error);

        // bu arada bordroya bağlandı: bayat
        cancellations.Item = cancellations.Item with { InOpenRun = true };
        Assert.Equal(HrErrors.CancellationStale, (await decide.Handle(new DecideCancellationCommand(T.Tenant, requestId, true, T.Audit()), default)).Error);
        cancellations.Item = cancellations.Item with { InOpenRun = false, Recovered = 2_000m };
        Assert.Equal(HrErrors.CancellationStale, (await decide.Handle(new DecideCancellationCommand(T.Tenant, requestId, true, T.Audit()), default)).Error);
        cancellations.Item = cancellations.Item with { Recovered = 1_000m };

        Assert.True((await decide.Handle(new DecideCancellationCommand(T.Tenant, requestId, true, T.Audit()), default)).IsSuccess);
        Assert.Equal(DecisionStatus.Approved, cancellations.Items[requestId].Status);
        Assert.Contains(_outbox.Events.OfType<PayrollChangedV1>(), e => e.Subject == "Cancellation" && e.Change == "Cancelled" && e.Detail.Contains("4000", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(DecisionStatus.Pending, 0, false, false)]
    [InlineData(DecisionStatus.Rejected, 0, false, false)]
    [InlineData(DecisionStatus.Approved, 5_000, false, false)] // tamamı tahsil edilmiş: kalan yok
    [InlineData(DecisionStatus.Approved, 0, true, false)] // açık koşuya bağlı
    [InlineData(DecisionStatus.Approved, 0, false, true)] // zaten iptal talebi var
    public async Task Items_that_are_not_cancellable_are_refused(DecisionStatus status, int recovered, bool inOpenRun, bool other)
    {
        var cancellations = new Cancellations { Item = new CancellableItem(E1, "TRY", 5_000m, status, recovered, inOpenRun, other) };
        var result = await new RequestCancellationHandler(cancellations, _outbox, _uow, new FixedClock())
            .Handle(new RequestCancellationCommand(T.Tenant, Guid.NewGuid(), PayrollItemKind.Advance, Guid.NewGuid(), T.Audit()), default);
        Assert.Equal(HrErrors.ItemNotCancellable, result.Error);
        Assert.Empty(cancellations.Items);
    }

    private sealed class Rates(PayrollRates active) : IPayrollRatesRepository
    {
        public PayrollRates Value => active;

        public Task<PayrollRates?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult<PayrollRates?>(active);

        public Task<PayrollRates?> Active(TenantId tenantId, CancellationToken ct) => Task.FromResult<PayrollRates?>(active);

        public Task<bool> HasPending(TenantId tenantId, CancellationToken ct) => Task.FromResult(false);

        public void Add(PayrollRates rates) => throw new NotSupportedException();

        public void SaveDecision(PayrollRates rates) => throw new NotSupportedException();

        public Task<IReadOnlyList<PayrollRates>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Advances : IAdvanceRepository
    {
        public Dictionary<Guid, Advance> Items { get; } = [];

        public Task<Advance?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

        public void Add(Advance advance) => Items[advance.Id] = advance;

        public Task LockEmployee(TenantId tenantId, EmployeeId employeeId, CancellationToken ct) => Task.CompletedTask;

        public Task<decimal> Outstanding(TenantId tenantId, EmployeeId employeeId, string currency, Guid? except, CancellationToken ct) => Task.FromResult(0m);

        public void SaveDecision(Advance advance)
        {
        }

        public Task<IReadOnlyList<Advance>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Pools(TroncPool pool) : ITroncRepository
    {
        public Task<TroncPool?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult<TroncPool?>(pool);

        public void Add(TroncPool p) => throw new NotSupportedException();

        public void SaveDecision(TroncPool p)
        {
        }

        public Task<IReadOnlyList<TroncPool>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Runs(PayrollRun run) : IPayrollRunRepository
    {
        public Task<PayrollRun?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult<PayrollRun?>(run);

        public void Add(PayrollRun r) => throw new NotSupportedException();

        public void Save(PayrollRun r)
        {
        }

        public Task<bool> ActiveExists(TenantId tenantId, int year, int month, CancellationToken ct) => Task.FromResult(false);

        public Task<IReadOnlyList<PayrollRunSummary>> List(TenantId tenantId, PayrollRunPageRequest page, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<(int LineNo, PayrollLine Line)>> Lines(TenantId tenantId, Guid runId, long? afterLineNo, int take, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Reader(PayrollInputs inputs) : IPayrollInputReader
    {
        public Task<PayrollInputs> Read(TenantId tenantId, PayrollRates rates, int year, int month, CancellationToken ct) => Task.FromResult(inputs);
    }

    private sealed class Cancellations : IPayrollCancellationRepository
    {
        public Dictionary<Guid, PayrollItemCancellation> Items { get; } = [];

        public CancellableItem? Item { get; set; }

        public Task<PayrollItemCancellation?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(id));

        public Task<CancellableItem?> FindItem(TenantId tenantId, PayrollItemKind kind, Guid itemId, Guid? exceptCancellationId, CancellationToken ct) => Task.FromResult(Item);

        public void Add(PayrollItemCancellation cancellation) => Items[cancellation.Id] = cancellation;

        public void SaveDecision(PayrollItemCancellation cancellation)
        {
        }

        public Task<IReadOnlyList<PayrollItemCancellation>> List(TenantId tenantId, DecisionPageRequest page, CancellationToken ct) => throw new NotSupportedException();
    }
}
