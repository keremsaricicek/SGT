using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.Treasury;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

public sealed class VaultHandlerTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly UserId Maker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    private static readonly UserId Checker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));
    private static readonly VaultOperationKind[] ExternalKinds = [VaultOperationKind.ExternalIn, VaultOperationKind.ExternalOut];

    private readonly Repo _repo = new();
    private readonly Uow _uow = new();

    [Fact]
    public async Task KK6_same_request_id_returns_same_operation_and_different_content_is_a_mismatch()
    {
        var id = Guid.NewGuid();
        var first = await Request(id, 100m);
        var again = await Request(id, 100m);
        var other = await Request(id, 200m);

        Assert.Equal(first.Value, again.Value);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, other.Error);
        Assert.Single(_repo.Operations);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task KK3_decide_requires_matching_family_and_different_user_then_updates_stock()
    {
        var id = (await Request(Guid.NewGuid(), 700m)).Value;

        Assert.Equal(FinanceErrors.VaultOperationNotFound, (await Decide(id, true, Checker, [VaultOperationKind.Count])).Error);
        Assert.Equal(FinanceErrors.VaultOperationNotFound, (await Decide(Guid.NewGuid(), true, Checker, ExternalKinds)).Error);
        Assert.Equal(FourEyesDecision.SameUser, (await Decide(id, true, Maker, ExternalKinds)).Error);
        Assert.True((await Decide(id, true, Checker, ExternalKinds)).IsSuccess);
        Assert.Equal(700m, _repo.Vault.Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public async Task Spec016_transfer_handlers_update_vault_and_shift_in_one_commit()
    {
        var shift = CashierShiftTests.OpenShift();
        _repo.Shifts.Items.Add(shift);
        var fund = (await Request(Guid.NewGuid(), 5_000m)).Value;
        await Decide(fund, true, Checker, ExternalKinds);
        var commitsBefore = _uow.Commits;

        var issue = await new RequestVaultOperationHandler(_repo, _repo.Shifts, new Policy(), _uow, new Clock()).Handle(new RequestVaultOperationCommand(
            Tenant, Guid.NewGuid(), VaultOperationKind.DrawerIssue, shift.Id, [new DrawerAmount(Instrument.Cash, "TRY", 2_000m)], "Dolum", Audit(Maker)), default);
        var decided = await Decide(issue.Value, true, Checker, [VaultOperationKind.DrawerIssue, VaultOperationKind.DrawerReturn]);

        Assert.True(decided.IsSuccess);
        Assert.Equal(commitsBefore + 2, _uow.Commits);
        Assert.Equal(3_000m, _repo.Vault.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(12_000m, shift.Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FinanceErrors.ShiftNotFound, (await new RequestVaultOperationHandler(_repo, _repo.Shifts, new Policy(), _uow, new Clock()).Handle(new RequestVaultOperationCommand(
            Tenant, Guid.NewGuid(), VaultOperationKind.DrawerIssue, Guid.NewGuid(), [new DrawerAmount(Instrument.Cash, "TRY", 1m)], "x", Audit(Maker)), default)).Error);
    }

    [Fact]
    public async Task KK8_stock_and_listing_handlers_use_the_query_port_with_clamped_page_size()
    {
        var query = new Query();
        var page = await new ListVaultOperationsHandler(query).Handle(new ListVaultOperationsQuery(Tenant, DecisionStatus.Pending, null, null, 5_000), default);
        var stock = await new GetVaultStockHandler(query).Handle(new GetVaultStockQuery(Tenant), default);

        Assert.Equal(ListVaultOperationsHandler.MaxLimit + 1, query.LastFilter!.Take);
        Assert.Empty(page.Items);
        Assert.Equal("Plaque", stock.Balances.Single().Instrument);
    }

    private static AuditContext Audit(UserId user) => new(user, "ANAKASA-1", ReasonCode.Of("VAULT"), Guid.NewGuid());

    private Task<Result<Guid>> Request(Guid id, decimal amount) =>
        new RequestVaultOperationHandler(_repo, _repo.Shifts, new Policy(), _uow, new Clock()).Handle(new RequestVaultOperationCommand(
            Tenant, id, VaultOperationKind.ExternalIn, null, [new DrawerAmount(Instrument.Cash, "TRY", amount)], "Banka", Audit(Maker)), default);

    private Task<Result> Decide(Guid id, bool approve, UserId by, IReadOnlyCollection<VaultOperationKind> kinds) =>
        new DecideVaultOperationHandler(_repo, _repo.Shifts, new Policy(), _uow, new Clock()).Handle(
            new DecideVaultOperationCommand(Tenant, id, approve, kinds, Audit(by)), default);

    private sealed class Repo : IVaultRepository
    {
        public Vault Vault { get; } = Vault.Empty(Tenant);

        public List<VaultOperation> Operations { get; } = [];

        public ShiftsFake Shifts { get; } = new();

        public Task<Vault> GetVault(TenantId tenantId, CancellationToken ct) => Task.FromResult(Vault);

        public Task<VaultOperation?> GetOperation(TenantId tenantId, Guid operationId, CancellationToken ct) =>
            Task.FromResult(Operations.SingleOrDefault(o => o.Id == operationId));

        public void Add(VaultOperation operation) => Operations.Add(operation);
    }

    private sealed class ShiftsFake : IShiftRepository
    {
        public List<CashierShift> Items { get; } = [];

        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(s => s.Id == shiftId));

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(false);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) => Task.FromResult<TransactionLookup?>(null);

        public Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) => Task.FromResult<Guid?>(null);

        public void Add(CashierShift shift) => Items.Add(shift);
    }

    [Fact]
    public async Task Spec019_consistency_is_true_only_when_every_balance_equals_the_ledger_total()
    {
        var query = new Query();
        var handler = new GetVaultConsistencyHandler(query, new Clock());

        Assert.True((await handler.Handle(new GetVaultConsistencyQuery(Tenant), default)).Consistent);
        query.LedgerTotal = 9.99m;
        var broken = await handler.Handle(new GetVaultConsistencyQuery(Tenant), default);

        Assert.False(broken.Consistent);
        Assert.Equal(0.01m, Assert.Single(broken.Lines).Difference);
    }

    private sealed class Policy : IVaultPolicyProvider
    {
        public Task<VaultPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(VaultPolicy.Default);
    }

    private sealed class Query : IVaultQuery
    {
        public VaultOperationFilter? LastFilter { get; private set; }

        public decimal LedgerTotal { get; set; } = 10m;

        public Task<IReadOnlyList<VaultConsistencyLine>> Consistency(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<VaultConsistencyLine>>([new VaultConsistencyLine("Plaque", "EUR", 10m, LedgerTotal)]);

        public Task<IReadOnlyList<DrawerAmount>> Stock(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<DrawerAmount>>([new DrawerAmount(Instrument.Plaque, "EUR", 10m)]);

        public Task<IReadOnlyList<VaultOperationView>> List(TenantId tenantId, VaultOperationFilter filter, CancellationToken ct)
        {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<VaultOperationView>>([]);
        }
    }

    private sealed class Uow : IFinanceUnitOfWork
    {
        public int Commits { get; private set; }

        public Task Commit(CancellationToken ct)
        {
            Commits++;
            return Task.CompletedTask;
        }
    }

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => CashierShiftTests.Now;
    }
}
