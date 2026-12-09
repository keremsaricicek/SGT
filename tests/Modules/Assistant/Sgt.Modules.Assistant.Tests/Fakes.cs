using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application;
using Sgt.Modules.Assistant.Application.Actions;
using Sgt.Modules.Assistant.Application.Chat;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Application.Stays;
using Sgt.Modules.Assistant.Domain;
using Sgt.Modules.CasinoPlayer.Contracts;

namespace Sgt.Modules.Assistant.Tests;

internal sealed class MutableClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = now;

    public void Advance(TimeSpan by) => UtcNow += by;
}

internal sealed class FakeOutbox : IAssistantOutbox
{
    public List<IIntegrationEvent> Events { get; } = [];

    public void Add(IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);
}

internal sealed class FakeUow : IAssistantUnitOfWork
{
    public int Commits { get; private set; }

    public Task Commit(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeToolLog : IToolCallLog
{
    public List<ToolCallRecord> Records { get; } = [];

    public void Add(ToolCallRecord record) => Records.Add(record);
}

internal sealed class FakePermissions : IPermissionChecker
{
    private readonly HashSet<(UserId, string)> _granted = [];

    public List<(UserId User, string Permission)> Asked { get; } = [];

    public void Grant(UserId user, params string[] permissions)
    {
        foreach (var p in permissions)
        {
            _granted.Add((user, p));
        }
    }

    public Task<bool> HasPermission(TenantId tenantId, UserId userId, string permission, CancellationToken ct)
    {
        Asked.Add((userId, permission));
        return Task.FromResult(_granted.Contains((userId, permission)));
    }
}

internal sealed class FakePlayers : IPlayerStatusQuery
{
    public Dictionary<Guid, PlayerStatusDto> Players { get; } = [];

    public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
        Task.FromResult(Players.GetValueOrDefault(playerId));
}

internal sealed class FakeSessions : IAssistantSessionRepository
{
    public Dictionary<Guid, AssistantSession> Items { get; } = [];

    public Task<AssistantSession?> Get(TenantId tenantId, UserId userId, Guid sessionId, CancellationToken ct) =>
        Task.FromResult(Items.TryGetValue(sessionId, out var s) && s.TenantId == tenantId && s.UserId == userId ? s : null);

    public void Add(AssistantSession session) => Items[session.Id] = session;

    public void SaveNewMessages(AssistantSession session) => Items[session.Id] = session;

    public Task<IReadOnlyList<SessionSummary>> List(TenantId tenantId, UserId userId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SessionSummary>>(Items.Values.Where(s => s.TenantId == tenantId && s.UserId == userId)
            .Select(s => new SessionSummary(s.Id, s.StartedAt, s.LastActivityAt, s.Messages.Count)).Take(take).ToList());

    public Task<bool> Delete(TenantId tenantId, UserId userId, Guid sessionId, CancellationToken ct) =>
        Task.FromResult(Items.TryGetValue(sessionId, out var s) && s.TenantId == tenantId && s.UserId == userId && Items.Remove(sessionId));

    public DateTimeOffset? LastCutoff { get; private set; }

    public Task<int> PurgeInactiveBefore(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct)
    {
        LastCutoff = cutoff;
        var old = Items.Values.Where(s => s.TenantId == tenantId && s.LastActivityAt < cutoff).Take(batch).Select(s => s.Id).ToList();
        old.ForEach(id => Items.Remove(id));
        return Task.FromResult(old.Count);
    }
}

internal sealed class FakeProposals : IProposalRepository
{
    public Dictionary<Guid, ActionProposal> Items { get; } = [];

    public Task<ActionProposal?> Get(TenantId tenantId, Guid proposalId, CancellationToken ct) =>
        Task.FromResult(Items.TryGetValue(proposalId, out var p) && p.TenantId == tenantId ? p : null);

    public void Add(ActionProposal proposal) => Items[proposal.Id] = proposal;

    public void SaveResolution(ActionProposal proposal) => Items[proposal.Id] = proposal;

    public Task<int> PurgeBefore(TenantId tenantId, DateTimeOffset cutoff, int batch, CancellationToken ct) => Task.FromResult(0);
}

internal sealed class FakeStays : IStayRequestRepository
{
    public Dictionary<Guid, StayRequest> Items { get; } = [];

    public List<WorkItem> WorkItems { get; } = [];

    public Task<StayRequest?> Get(TenantId tenantId, Guid id, CancellationToken ct) =>
        Task.FromResult(Items.TryGetValue(id, out var s) && s.TenantId == tenantId ? s : null);

    public void Add(StayRequest request) => Items[request.Id] = request;

    public void SaveDecision(StayRequest request, WorkItem? createdWorkItem)
    {
        if (createdWorkItem is not null)
        {
            WorkItems.Add(createdWorkItem);
        }
    }

    public Task<IReadOnlyList<StayRequestView>> List(TenantId tenantId, StayRequestFilter filter, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StayRequestView>>([]);
}

/// <summary>Senaryolu sahte model: sıradaki adımları döner ve aldığı girdileri kaydeder.</summary>
internal sealed class ScriptedModel(params Func<ModelInput, ModelStep>[] steps) : ILocalModel
{
    private int _next;

    public List<ModelInput> Inputs { get; } = [];

    public Task<ModelStep> Next(ModelInput input, CancellationToken ct)
    {
        Inputs.Add(input);
        var step = steps[Math.Min(_next++, steps.Length - 1)];
        return Task.FromResult(step(input));
    }
}

/// <summary>Sahte araç: çıktısı ve çağrı sayısı ayarlanabilir.</summary>
internal sealed class StubTool(string name, string permission, string output) : IAssistantTool
{
    public int Calls { get; private set; }

    public string Name => name;

    public string RequiredPermission => permission;

    public Task<Result<string>> Run(ToolContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Result.Success(output));
    }
}

internal sealed class World
{
    public static readonly TenantId Tenant = new(Guid.NewGuid());
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    public UserId Alice { get; } = UserId.New();

    public UserId Bob { get; } = UserId.New();

    public MutableClock Clock { get; } = new(Now);

    public FakePermissions Permissions { get; } = new();

    public FakeOutbox Outbox { get; } = new();

    public FakeUow Uow { get; } = new();

    public FakeToolLog ToolLog { get; } = new();

    public FakeSessions Sessions { get; } = new();

    public FakeProposals Proposals { get; } = new();

    public FakeStays Stays { get; } = new();

    public FakePlayers Players { get; } = new();

    public StubTool Daily { get; } = new(AssistantTools.DailySummary, "report.daily:view", "Günlük özet verisi");

    public SlidingWindowRateLimiter Limiter => field ??= new SlidingWindowRateLimiter(Clock);

    public static AuditContext Audit(UserId user) => new(user, "PC-1", ReasonCode.Of("ASK"), Guid.NewGuid());

    public CreateStayRequestHandler CreateStay => new(Stays, Players, Outbox, Uow, Clock);

    public ActionRegistry Actions => new([new StayRequestActionExecutor(CreateStay)]);

    public ToolRunner Runner(params IAssistantTool[] tools) => new(new ToolRegistry(tools), Permissions, ToolLog, Outbox, Clock);

    public ProposalService Proposer => new(Actions, Permissions, Proposals, Outbox, Clock);

    public AskAssistantHandler Ask(ILocalModel model, params IAssistantTool[] tools) =>
        new(Sessions, new AssistantTurn(model, Runner(tools), Proposer, Clock), Limiter, Uow, Clock);

    public ConfirmActionHandler Confirm => new(Proposals, Actions, Permissions, new ActionEvents(Outbox, Clock), Uow, Clock);

    public Guid NewPlayer(bool restricted = false)
    {
        var id = Guid.NewGuid();
        Players.Players[id] = new PlayerStatusDto(id, "P000001", restricted);
        return id;
    }
}
