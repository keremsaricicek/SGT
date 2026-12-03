using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;
using Sgt.Modules.GamingFloor.Contracts;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 019: GamingFloor el sonucu olayı oyuncu hesabına işlenir (idempotent); iş kuralı reddi açık kayda yazılır, hata fırlatılmaz.</summary>
public sealed class HandResultConsumerTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly Guid PlayerId = CashierShiftTests.Player;

    private readonly PlayerAccountHandlerTests.Repo _accounts = new();
    private readonly PlayerAccountHandlerTests.Players _players = new();
    private readonly PlayerAccountHandlerTests.Query _query = new();
    private readonly PlayerAccountHandlerTests.Uow _uow = new();
    private readonly Rejects _rejects = new();
    private readonly Inbox _inbox = new();

    [Fact]
    public async Task Hand_event_becomes_one_hand_result_keyed_by_request_id_and_replays_are_harmless()
    {
        await Fund();
        var e = Event(-5_000m);

        await Consumer().Handle(e, default);
        await Consumer().Handle(e, default); // aynı olay: inbox
        await Consumer().Handle(e with { EventId = Guid.NewGuid() }, default); // aynı istek, yeni olay kimliği: işlem anahtarı

        var tx = Assert.Single(_accounts.Transactions, t => t.Kind == AccountTransactionKind.HandResult);
        Assert.Equal((e.RequestId, AccountTransactionKind.HandResult, -5_000m), (tx.Id, tx.Kind, tx.Amount));
        Assert.Empty(_rejects.Items);
    }

    [Fact]
    public async Task Non_hand_events_are_ignored()
    {
        await Consumer().Handle(Event(500m) with { Kind = "Adjustment" }, default);

        Assert.Empty(_accounts.Transactions);
        Assert.Empty(_rejects.Items);
    }

    [Theory]
    [InlineData("restricted")]
    [InlineData("table")]
    [InlineData("ceiling")]
    public async Task Rejected_hand_is_recorded_not_thrown_and_not_repeated(string reason)
    {
        var delta = 100m;
        switch (reason)
        {
            case "restricted":
                _players.Restricted = true;
                break;
            case "table":
                _query.TableStock = 10m;
                break;
            default:
                delta = 6_000_000m;
                _query.TableStock = 99_000_000m;
                break;
        }

        var e = Event(delta);
        await Consumer().Handle(e, default);
        await Consumer().Handle(e with { EventId = Guid.NewGuid() }, default);

        var rejected = Assert.Single(_rejects.Items);
        Assert.Equal(e.RequestId, rejected.RequestId);
        Assert.Equal(e.Audit, rejected.Audit);
        Assert.Equal(reason switch { "restricted" => "Finance.PlayerRestricted", "table" => "Finance.TableInsufficient", _ => "Finance.AmountAboveCeiling" }, rejected.ErrorCode);
        Assert.Empty(_accounts.Transactions);
    }

    [Fact]
    public async Task A_losing_hand_by_a_restricted_player_is_still_recorded()
    {
        await Fund();
        _players.Restricted = true;

        await Consumer().Handle(Event(-300m), default);

        Assert.Single(_accounts.Transactions, t => t.Kind == AccountTransactionKind.HandResult);
        Assert.Empty(_rejects.Items);
    }

    private async Task Fund()
    {
        var account = await _accounts.GetAccount(Tenant, PlayerId, default);
        _accounts.Add(account.BuyIn(Guid.NewGuid(), CashierShiftTests.OpenShift(), Instrument.Chips, "TRY", 10_000m, PlayerAccountPolicy.Default, CashierShiftTests.Audit(), CashierShiftTests.Now).Value);
    }

    private HandResultConsumer Consumer() => new(
        new RecordHandHandler(new PlayerAccountOperation(_accounts, _players, new PlayerAccountHandlerTests.Policy(), _uow), _query, new PlayerAccountHandlerTests.Clock()),
        _rejects, _inbox, _uow, new PlayerAccountHandlerTests.Clock());

    private static PlayerChipsChangedV1 Event(decimal delta) => new(
        Guid.NewGuid(), Guid.NewGuid(), CashierShiftTests.Now, Tenant, new AuditContext(UserId.New(), "INSP-1", ReasonCode.Of("HAND"), Guid.NewGuid()),
        Guid.NewGuid(), Guid.NewGuid(), PlayerId, Guid.NewGuid(), "BJ-1", "TRY", 3, "Hand", 100m, delta, 1_000m, 100m, 1);

    private sealed class Rejects : IRejectedHandRepository
    {
        public List<RejectedHandResult> Items { get; } = [];

        public Task<bool> Exists(TenantId tenantId, Guid requestId, CancellationToken ct) => Task.FromResult(Items.Any(r => r.RequestId == requestId));

        public void Add(RejectedHandResult rejected) => Items.Add(rejected);
    }

    private sealed class Inbox : IFinanceInbox
    {
        private readonly HashSet<(Guid, string)> _seen = [];

        public Task<bool> AlreadyProcessed(Guid eventId, string handler, CancellationToken ct) => Task.FromResult(_seen.Contains((eventId, handler)));

        public void MarkProcessed(Guid eventId, string handler) => _seen.Add((eventId, handler));
    }
}
