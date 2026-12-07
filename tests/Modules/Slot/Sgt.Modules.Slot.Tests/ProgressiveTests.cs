using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Application.Progressive;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

internal sealed class FakeProgressives : IProgressiveRepository
{
    public List<ProgressiveJackpot> Jackpots { get; } = [];

    public List<ProgressiveMovement> Moves { get; } = [];

    public List<ProgressiveHit> Hits { get; } = [];

    public Task<ProgressiveJackpot?> Get(TenantId tenantId, Guid id, CancellationToken ct) => Task.FromResult(Jackpots.FirstOrDefault(j => j.TenantId == tenantId && j.Id == id));

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => Task.FromResult(Jackpots.Any(j => j.TenantId == tenantId && j.Code == code));

    public Task<IReadOnlyList<ProgressiveJackpot>> List(TenantId tenantId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProgressiveJackpot>>(Jackpots.Where(j => j.TenantId == tenantId).Take(take).ToList());

    public void Add(ProgressiveJackpot jackpot) => Jackpots.Add(jackpot);

    public void Update(ProgressiveJackpot jackpot)
    {
    }

    public Task<ProgressiveMovement?> GetMovement(TenantId tenantId, ProgressiveMovementKind kind, Guid requestId, CancellationToken ct) =>
        Task.FromResult(Moves.FirstOrDefault(m => m.TenantId == tenantId && m.Kind == kind && m.RequestId == requestId));

    public Task<IReadOnlyList<ProgressiveHit>> ListHits(TenantId tenantId, bool pendingOnly, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProgressiveHit>>(Hits.Where(h => h.TenantId == tenantId && (!pendingOnly || h.Decision.IsPending)).Take(take).ToList());

    public Task<IReadOnlyList<ProgressiveMovement>> Movements(TenantId tenantId, Guid jackpotId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ProgressiveMovement>>(Moves.Where(m => m.TenantId == tenantId && m.JackpotId == jackpotId).Take(take).ToList());

    public void AddMovement(ProgressiveMovement movement) => Moves.Add(movement);

    public Task<ProgressiveHit?> GetHit(TenantId tenantId, Guid hitId, CancellationToken ct) => Task.FromResult(Hits.FirstOrDefault(h => h.TenantId == tenantId && h.Id == hitId));

    public Task<bool> HasPendingHit(TenantId tenantId, Guid jackpotId, CancellationToken ct) =>
        Task.FromResult(Hits.Any(h => h.TenantId == tenantId && h.JackpotId == jackpotId && h.Decision.IsPending));

    public void AddHit(ProgressiveHit hit) => Hits.Add(hit);

    public void UpdateHit(ProgressiveHit hit)
    {
    }
}

/// <summary>Progressive jackpot (Spec 075): tanım, katkı idempotency, dört göz vuruş, bakiye = hareketler toplamı.</summary>
public sealed class ProgressiveTests
{
    private static readonly TenantId Tenant = SlotWorld.Tenant;

    private readonly SlotWorld _w = new();
    private readonly FakeProgressives _repo = new();

    private Task<Result<Guid>> Define(Guid? id = null, string code = "GRAND-1", decimal seed = 1000m, decimal percent = 1.5m, decimal? ceiling = null, string currency = "TRY") =>
        new DefineProgressiveHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(
            new DefineProgressiveCommand(Tenant, id ?? Guid.NewGuid(), code, "Grand", ProgressiveLevel.Grand, currency, seed, percent, ceiling, SlotWorld.Audit()), default);

    private Task<Result<ContributionResult>> Contribute(Guid jackpot, Guid requestId, decimal amount) =>
        new ContributeProgressiveHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(new ContributeProgressiveCommand(Tenant, jackpot, requestId, amount, SlotWorld.Audit()), default);

    private Task<Result<Guid>> RequestHit(Guid jackpot, Guid hitId, AuditContext audit, string asset = "SS-001") =>
        new RequestProgressiveHitHandler(_repo, _w.Machines, _w.Outbox, _w.Uow, _w.Clock).Handle(new RequestProgressiveHitCommand(Tenant, hitId, jackpot, asset, "hit", audit), default);

    private Task<Result> Decide(Guid hitId, AuditContext audit, bool approve = true, decimal? expected = null) =>
        new DecideProgressiveHitHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(
            new DecideProgressiveHitCommand(Tenant, hitId, approve, expected ?? _repo.Hits.First(h => h.Id == hitId).ExpectedAward, audit), default);

    [Fact]
    public async Task Define_is_idempotent_and_code_is_unique()
    {
        var id = Guid.NewGuid();
        Assert.True((await Define(id)).IsSuccess);

        Assert.True((await Define(id)).IsSuccess);
        Assert.Single(_repo.Jackpots);
        Assert.Equal(ProgressiveErrors.DuplicateMismatch, (await Define(id, seed: 5m)).Error);
        Assert.Equal(ProgressiveErrors.CodeTaken, (await Define(Guid.NewGuid())).Error);
    }

    [Theory]
    [InlineData("A", 1000, 1.5, "TRY")]
    [InlineData("OK-1", -1, 1.5, "TRY")]
    [InlineData("OK-1", 1000, 101, "TRY")]
    [InlineData("OK-1", 1000, 1.5, "JPY")]
    public async Task Invalid_definition_is_rejected(string code, double seed, double percent, string currency)
    {
        var result = await Define(code: code, seed: (decimal)seed, percent: (decimal)percent, currency: currency);

        Assert.True(result.IsFailure);
        Assert.Empty(_repo.Jackpots);
    }

    [Fact]
    public async Task Contribution_rounds_away_from_zero_and_repeat_returns_stored_amount()
    {
        var id = (await Define(percent: 1.5m)).Value;
        var req = Guid.NewGuid();

        var first = await Contribute(id, req, 33.33m);
        var again = await Contribute(id, req, 33.33m);

        Assert.Equal(0.50m, first.Value.Contribution);
        Assert.Equal(0.50m, again.Value.Contribution);
        Assert.Equal(1000.50m, _repo.Jackpots[0].Balance);
        Assert.Single(_repo.Moves);
        Assert.Equal(ProgressiveErrors.DuplicateMismatch, (await Contribute(id, req, 40m)).Error);
    }

    [Fact]
    public async Task Ceiling_caps_the_balance_and_balance_equals_seed_plus_movements()
    {
        var id = (await Define(seed: 100m, percent: 10m, ceiling: 105m)).Value;

        await Contribute(id, Guid.NewGuid(), 30m);
        await Contribute(id, Guid.NewGuid(), 30m);

        Assert.Equal(105m, _repo.Jackpots[0].Balance);
        Assert.Equal(_repo.Jackpots[0].Balance, 100m + _repo.Moves.Sum(m => m.Delta));
    }

    [Fact]
    public async Task Invalid_contribution_base_is_rejected()
    {
        var id = (await Define()).Value;

        Assert.True((await Contribute(id, Guid.NewGuid(), 0m)).IsFailure);
        Assert.True((await Contribute(id, Guid.NewGuid(), 1.234m)).IsFailure);
        Assert.Empty(_repo.Moves);
    }

    [Fact]
    public async Task Hit_requires_a_different_approver_and_resets_balance_to_seed()
    {
        _w.AddMachine();
        var id = (await Define(seed: 1000m, percent: 10m)).Value;
        await Contribute(id, Guid.NewGuid(), 500m);
        var requester = SlotWorld.Audit();
        var hitId = Guid.NewGuid();
        await RequestHit(id, hitId, requester);

        var self = await Decide(hitId, requester);
        var ok = await Decide(hitId, SlotWorld.Audit());
        var twice = await Decide(hitId, SlotWorld.Audit());

        Assert.Equal(FourEyesDecision.SameUser, self.Error);
        Assert.True(ok.IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, twice.Error);
        Assert.Equal(1000m, _repo.Jackpots[0].Balance);
        var hitMove = Assert.Single(_repo.Moves, m => m.Kind == ProgressiveMovementKind.Hit);
        Assert.Equal(-50m, hitMove.Delta);
        var ev = Assert.Single(_w.Outbox.Events.OfType<ProgressiveJackpotHitV1>());
        Assert.Equal(50m, ev.AwardedAmount);
        Assert.NotEqual(Guid.Empty, ev.Audit.CorrelationId);
    }

    [Fact]
    public async Task Hit_request_is_idempotent_one_pending_per_jackpot_and_machine_must_exist()
    {
        _w.AddMachine();
        var id = (await Define()).Value;
        await Contribute(id, Guid.NewGuid(), 500m);
        var audit = SlotWorld.Audit();
        var hitId = Guid.NewGuid();

        Assert.True((await RequestHit(id, hitId, audit)).IsSuccess);
        Assert.True((await RequestHit(id, hitId, audit)).IsSuccess);
        Assert.Equal(ProgressiveErrors.HitAlreadyPending, (await RequestHit(id, Guid.NewGuid(), audit)).Error);
        Assert.Equal(ProgressiveErrors.DuplicateMismatch, (await RequestHit(id, hitId, audit, asset: "SS-002")).Error);
        Assert.Single(_repo.Hits);
    }

    [Fact]
    public async Task Unknown_machine_and_nothing_to_award_are_rejected()
    {
        var id = (await Define()).Value;
        Assert.Equal(SlotErrors.MachineNotFound, (await RequestHit(id, Guid.NewGuid(), SlotWorld.Audit(), "NOPE")).Error);

        _w.AddMachine();
        var requested = await RequestHit(id, Guid.NewGuid(), SlotWorld.Audit());

        Assert.Equal(ProgressiveErrors.NothingToAward, requested.Error);
    }

    [Fact]
    public async Task Inactive_jackpot_takes_no_contribution_or_hit()
    {
        _w.AddMachine();
        var id = (await Define()).Value;
        await new SetProgressiveActiveHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(new SetProgressiveActiveCommand(Tenant, id, false, SlotWorld.Audit()), default);

        Assert.Equal(ProgressiveErrors.Inactive, (await Contribute(id, Guid.NewGuid(), 10m)).Error);
        Assert.Equal(ProgressiveErrors.Inactive, (await RequestHit(id, Guid.NewGuid(), SlotWorld.Audit())).Error);
    }

    [Fact]
    public async Task Other_tenant_cannot_see_the_jackpot()
    {
        var id = (await Define()).Value;

        var result = await new ContributeProgressiveHandler(_repo, _w.Outbox, _w.Uow, _w.Clock).Handle(
            new ContributeProgressiveCommand(new TenantId(Guid.NewGuid()), id, Guid.NewGuid(), 10m, SlotWorld.Audit()), default);

        Assert.Equal(ProgressiveErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task Pending_hit_freezes_contributions_and_approver_must_confirm_the_requested_amount()
    {
        _w.AddMachine();
        var id = (await Define(seed: 1000m, percent: 10m)).Value;
        await Contribute(id, Guid.NewGuid(), 500m);
        var hitId = Guid.NewGuid();
        await RequestHit(id, hitId, SlotWorld.Audit());

        var frozen = await Contribute(id, Guid.NewGuid(), 100m);
        var wrong = await Decide(hitId, SlotWorld.Audit(), expected: 999m);

        Assert.Equal(ProgressiveErrors.ContributionsFrozen, frozen.Error);
        Assert.Equal(ProgressiveErrors.AmountChanged, wrong.Error);
        Assert.Equal(1050m, _repo.Jackpots[0].Balance);
        Assert.True((await Decide(hitId, SlotWorld.Audit(), expected: 50m)).IsSuccess);
    }

    [Fact]
    public async Task Contribution_id_equal_to_a_hit_id_does_not_collide_with_the_hit_movement()
    {
        _w.AddMachine();
        var id = (await Define(seed: 1000m, percent: 10m)).Value;
        var shared = Guid.NewGuid();
        await Contribute(id, Guid.NewGuid(), 500m);
        await RequestHit(id, shared, SlotWorld.Audit());
        await Decide(shared, SlotWorld.Audit());

        var again = await Contribute(id, shared, 100m);

        Assert.True(again.IsSuccess);
        Assert.Equal(1010m, _repo.Jackpots[0].Balance);
    }

    [Fact]
    public async Task Manual_contribution_is_capped_and_every_contribution_is_audited()
    {
        var id = (await Define()).Value;

        var big = await Contribute(id, Guid.NewGuid(), 10_000.01m);
        await Contribute(id, Guid.NewGuid(), 100m);

        Assert.Equal(ProgressiveErrors.ManualLimitExceeded, big.Error);
        Assert.Single(_w.Outbox.Events.OfType<SlotChangedV1>(), e => e.Kind == "ProgressiveContribution");
    }
}
