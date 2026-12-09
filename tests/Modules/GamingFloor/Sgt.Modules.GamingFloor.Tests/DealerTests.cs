using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Dealers;
using Sgt.Modules.GamingFloor.Application.Tables;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Tests;

public sealed class DealerTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly DateTimeOffset T0 = new(2026, 10, 26, 20, 0, 0, TimeSpan.Zero);

    private readonly FloorFakes.Tables _tables = new();
    private readonly FloorFakes.Events _events = new();
    private readonly FloorFakes.UnitOfWork _uow = new();
    private readonly FloorFakes.ManualClock _clock = new() { UtcNow = T0 };
    private readonly Repo _repo = new();

    private static AuditContext Audit() => new(UserId.New(), "PIT-1", ReasonCode.Of("ROTATION"), Guid.NewGuid());

    [Fact]
    public async Task Assign_is_idempotent_and_rejects_changed_payload()
    {
        var table = await NewTable("BJ-01");
        var dealer = Guid.NewGuid();
        var id = Guid.NewGuid();

        var first = await Assign(id, table, dealer, "d-07");
        var again = await Assign(id, table, dealer, "D-07");

        Assert.Equal(first.Value, again.Value);
        Assert.Single(_repo.Items);
        Assert.Equal(FloorErrors.DuplicateRequestMismatch, (await Assign(id, table, dealer, "D-08")).Error);
    }

    [Fact]
    public async Task Rotation_releases_previous_dealer_at_the_table_and_dealer_elsewhere()
    {
        var t1 = await NewTable("BJ-01");
        var t2 = await NewTable("BJ-02");
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await Assign(Guid.NewGuid(), t1, a, "A1");
        await Assign(Guid.NewGuid(), t2, b, "B1");

        await Assign(Guid.NewGuid(), t1, b, "B1");

        var open = _repo.Items.Where(x => x.EndedAt is null).ToList();
        Assert.Single(open);
        Assert.Equal(b, open[0].DealerId);
        Assert.Equal(t1, open[0].TableId);
        Assert.Contains(_events.Items, e => e.Kind == FloorChangeKind.DealerReleased);
    }

    [Fact]
    public async Task Same_dealer_at_same_table_returns_existing_assignment()
    {
        var t = await NewTable("BJ-01");
        var d = Guid.NewGuid();
        var first = await Assign(Guid.NewGuid(), t, d, "A1");
        var second = await Assign(Guid.NewGuid(), t, d, "A1");
        Assert.Equal(first.Value, second.Value);
        Assert.Single(_repo.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("Ayşe")]
    public async Task Invalid_dealer_code_is_rejected(string code)
    {
        var t = await NewTable("BJ-01");
        Assert.Equal(DealerErrors.InvalidDealerCode, (await Assign(Guid.NewGuid(), t, Guid.NewGuid(), code)).Error);
    }

    [Fact]
    public async Task End_is_idempotent_and_unknown_assignment_is_not_found()
    {
        var t = await NewTable("BJ-01");
        var id = (await Assign(Guid.NewGuid(), t, Guid.NewGuid(), "A1")).Value;
        var handler = new EndDealerAssignmentHandler(_repo, _events, _uow, _clock);

        Assert.True((await handler.Handle(new EndDealerAssignmentCommand(Tenant, id, Audit()), default)).IsSuccess);
        var releases = _events.Items.Count(e => e.Kind == FloorChangeKind.DealerReleased);
        Assert.True((await handler.Handle(new EndDealerAssignmentCommand(Tenant, id, Audit()), default)).IsSuccess);

        Assert.Equal(releases, _events.Items.Count(e => e.Kind == FloorChangeKind.DealerReleased));
        Assert.Equal(DealerErrors.AssignmentNotFound, (await handler.Handle(new EndDealerAssignmentCommand(Tenant, Guid.NewGuid(), Audit()), default)).Error);
    }

    [Fact]
    public async Task Assignments_are_tenant_scoped()
    {
        var t = await NewTable("BJ-01");
        var id = (await Assign(Guid.NewGuid(), t, Guid.NewGuid(), "A1")).Value;
        var other = new TenantId(Guid.NewGuid());
        var end = await new EndDealerAssignmentHandler(_repo, _events, _uow, _clock).Handle(new EndDealerAssignmentCommand(other, id, Audit()), default);
        Assert.Equal(DealerErrors.AssignmentNotFound, end.Error);
    }

    private async Task<Guid> NewTable(string code) =>
        (await new DefineTableHandler(_tables, _uow, _clock).Handle(new DefineTableCommand(Tenant, code, GameType.Blackjack, "TRY", 50m, 5_000m, 2.5m, 60, Audit()), default)).Value;

    private Task<Result<Guid>> Assign(Guid id, Guid table, Guid dealer, string code) =>
        new AssignDealerHandler(_repo, _tables, _events, _uow, _clock).Handle(new AssignDealerCommand(Tenant, id, table, dealer, code, Audit()), default);

    private sealed class Repo : IDealerAssignmentRepository
    {
        public List<DealerAssignment> Items { get; } = [];

        public Task<DealerAssignment?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(a => a.TenantId == tenantId && a.Id == id));

        public Task<DealerAssignment?> OpenForTable(TenantId tenantId, Guid tableId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(a => a.TenantId == tenantId && a.TableId == tableId && a.EndedAt is null));

        public Task<DealerAssignment?> OpenForDealer(TenantId tenantId, Guid dealerId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(a => a.TenantId == tenantId && a.DealerId == dealerId && a.EndedAt is null));

        public Task<IReadOnlyList<DealerAssignment>> List(TenantId tenantId, Guid? tableId, bool openOnly, DateTimeOffset? from, DateTimeOffset? to, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<DealerAssignment>>(Items.Where(a => a.TenantId == tenantId && (tableId == null || a.TableId == tableId) && (!openOnly || a.EndedAt is null)).Take(take).ToList());

        public void Add(DealerAssignment assignment) => Items.Add(assignment);

        public void Update(DealerAssignment assignment)
        {
        }
    }
}
