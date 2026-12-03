using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

public sealed class PlayerAccountHandlerTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly Guid PlayerId = CashierShiftTests.Player;
    private static readonly UserId Maker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    private static readonly UserId Checker = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));

    private readonly Repo _repo = new();
    private readonly Shifts _shifts = new();
    private readonly Players _players = new();
    private readonly Query _query = new();
    private readonly Exposure _exposure = new();
    private readonly Uow _uow = new();
    private readonly CashierShift _shift = CashierShiftTests.OpenShift();

    public PlayerAccountHandlerTests() => _shifts.Items.Add(_shift);

    private static AuditContext Cashier() => CashierShiftTests.Audit();

    private static AuditContext By(UserId user) => new(user, "MUDUR-1", ReasonCode.Of("ACCOUNT"), Guid.NewGuid());

    private PlayerAccountOperation Operation() => new(_repo, _players, new Policy(), _uow);

    private Task<Result<AccountTransactionResult>> BuyIn(Guid id, decimal amount, Guid? player = null, Guid? shift = null) =>
        new BuyInHandler(Operation(), _shifts, new Clock()).Handle(
            new CageAccountCommand(Tenant, id, player ?? PlayerId, shift ?? _shift.Id, Instrument.Chips, "TRY", amount, Cashier()), default);

    private Task<Result<AccountTransactionResult>> CashOut(Guid id, decimal amount, Instrument source = Instrument.Chips) =>
        new CashOutHandler(Operation(), _shifts, _exposure, new Clock()).Handle(
            new CageAccountCommand(Tenant, id, PlayerId, _shift.Id, source, "TRY", amount, Cashier()), default);

    private Task<Result<AccountTransactionResult>> Hand(decimal delta, decimal? bet = null) =>
        new RecordHandHandler(Operation(), _query, new Clock()).Handle(new RecordHandCommand(Tenant, Guid.NewGuid(), PlayerId, "BJ-1", "TRY", delta, By(Maker), bet), default);

    private Task<Result<Guid>> RequestDiscount(Guid id, decimal amount) =>
        new RequestDiscountHandler(_repo, _query, _players, new Policy(), _uow, new Clock()).Handle(
            new RequestDiscountCommand(Tenant, id, PlayerId, "TRY", amount, "Kayıp iadesi", By(Maker)), default);

    private Task<Result> Decide(Guid id, bool approve, UserId by) =>
        new DecideDiscountHandler(_repo, _query, _players, new Policy(), _uow, new Clock()).Handle(new DecideDiscountCommand(Tenant, id, approve, By(by)), default);

    [Fact]
    public async Task Hand_win_cannot_exceed_the_table_stock_and_a_loss_is_always_allowed()
    {
        await BuyIn(Guid.NewGuid(), 1_000m);
        _query.TableStock = 400m;

        Assert.Equal(FinanceErrors.TableInsufficient, (await Hand(400.01m)).Error);
        Assert.True((await Hand(400m)).IsSuccess);
        _query.TableStock = 0m;
        Assert.True((await Hand(-100m)).IsSuccess);
        Assert.Equal(By(Maker).Actor, _query.LastActor);
        Assert.Equal(2, _repo.Transactions.Count(t => t.Kind == AccountTransactionKind.HandResult));
    }

    [Fact]
    public async Task Hand_win_is_flagged_when_the_actors_daily_total_reaches_the_threshold_but_is_not_blocked()
    {
        _query.ActorWins = 9_999_000m;
        var below = await Hand(500m);
        var reached = await Hand(1_000m);
        var loss = await Hand(-1_000m);

        Assert.True(below.IsSuccess && reached.IsSuccess && loss.IsSuccess);
        var kinds = _repo.Transactions.Where(t => t.Kind == AccountTransactionKind.HandResult).Select(t => t.PendingChanges.Any(c => c.Kind == AccountChangeKind.Flagged)).ToList();
        Assert.Equal([false, true, false], kinds);
    }

    [Fact]
    public async Task Hand_delta_far_above_the_bet_is_flagged_but_not_blocked_and_needs_no_second_approval()
    {
        await BuyIn(Guid.NewGuid(), 5_000m);
        _query.TableStock = 99_000_000m;

        var normal = await Hand(500m, bet: 10m); // 50 kat: sınırda, işaretlenmez
        var winTooMuch = await Hand(1_000_000m, bet: 10m);
        var lossTooMuch = await Hand(-600m, bet: 10m);
        var unknownBet = await Hand(40m);

        Assert.True(normal.IsSuccess && winTooMuch.IsSuccess && lossTooMuch.IsSuccess && unknownBet.IsSuccess);
        Assert.All(new[] { normal, winTooMuch, lossTooMuch, unknownBet }, r => Assert.Equal("Approved", r.Value.Status));
        var flagged = _repo.Transactions.Where(t => t.Kind == AccountTransactionKind.HandResult).Select(t => t.PendingChanges.Any(c => c.Kind == AccountChangeKind.Flagged)).ToList();
        Assert.Equal([false, true, true, false], flagged);
    }

    [Fact]
    public async Task Marker_chips_cannot_be_cashed_out_before_the_debt_is_closed()
    {
        await BuyIn(Guid.NewGuid(), 12_000m);
        _exposure.Debt = 10_000m;

        Assert.Equal(FinanceErrors.MarkerChipsLocked, (await CashOut(Guid.NewGuid(), 2_000.01m)).Error);
        Assert.True((await CashOut(Guid.NewGuid(), 2_000m)).IsSuccess);
        Assert.Equal(FinanceErrors.MarkerChipsLocked, (await CashOut(Guid.NewGuid(), 1m)).Error);
        _exposure.Debt = 0m;
        Assert.True((await CashOut(Guid.NewGuid(), 1m)).IsSuccess);
    }

    [Fact]
    public async Task KK8_same_request_id_returns_the_stored_result_and_a_different_content_is_a_mismatch()
    {
        var id = Guid.NewGuid();
        var first = await BuyIn(id, 500m);
        var again = await BuyIn(id, 500m);
        var other = await BuyIn(id, 600m);
        var otherPlayer = await BuyIn(id, 500m, player: Guid.NewGuid());

        Assert.Equal(first.Value.TransactionId, again.Value.TransactionId);
        Assert.Equal(first.Value.Movements, again.Value.Movements);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, other.Error);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, otherPlayer.Error);
        Assert.Single(_repo.Transactions);
        Assert.Equal(1, _uow.Commits);
        Assert.Equal(500m, (await _repo.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
    }

    [Fact]
    public async Task KK6_restricted_player_cannot_receive_value_but_can_cash_out_existing_balance_and_book_a_loss()
    {
        await BuyIn(Guid.NewGuid(), 1_000m);
        await Hand(500m);
        _players.Restricted = true;

        Assert.Equal(FinanceErrors.PlayerRestricted, (await BuyIn(Guid.NewGuid(), 10m)).Error);
        Assert.Equal(FinanceErrors.PlayerRestricted, (await Hand(10m)).Error);
        Assert.Equal(FinanceErrors.PlayerRestricted, (await new ExchangePlaqueHandler(Operation(), new Clock()).Handle(
            new ExchangePlaqueCommand(Tenant, Guid.NewGuid(), PlayerId, "BJ-1", "TRY", 1m, By(Maker)), default)).Error);
        Assert.Equal(FinanceErrors.PlayerRestricted, (await RequestDiscount(Guid.NewGuid(), 1m)).Error);
        Assert.True((await Hand(-100m)).IsSuccess);
        Assert.True((await CashOut(Guid.NewGuid(), 1_400m)).IsSuccess);
        Assert.Equal(0m, (await _repo.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
    }

    [Fact]
    public async Task KK6_restriction_blocks_discount_approval_too_but_rejection_is_allowed()
    {
        _query.NetFlowValue = 10_000m;
        var id = (await RequestDiscount(Guid.NewGuid(), 3_000m)).Value;
        _players.Restricted = true;

        Assert.Equal(FinanceErrors.PlayerRestricted, (await Decide(id, true, Checker)).Error);
        Assert.True((await Decide(id, false, Checker)).IsSuccess);
    }

    [Fact]
    public async Task Unknown_player_and_unknown_shift_are_not_found()
    {
        Assert.Equal(FinanceErrors.PlayerNotFound, (await BuyIn(Guid.NewGuid(), 10m, player: Guid.NewGuid())).Error);
        Assert.Equal(FinanceErrors.ShiftNotFound, (await BuyIn(Guid.NewGuid(), 10m, shift: Guid.NewGuid())).Error);
        Assert.Empty(_repo.Transactions);
    }

    [Fact]
    public async Task KK5_discount_uses_the_business_day_net_loss_and_pending_requests_consume_the_ceiling()
    {
        _query.NetFlowValue = 10_000m; // buy-in 10.000, hâlâ masada hiçbir şey yok → net kayıp 10.000, tavan 3.000

        var first = await RequestDiscount(Guid.NewGuid(), 2_000m);
        _query.Discounted = 2_000m; // bekleyen 2.000 tavanı tüketir: kalan 3.000 − 2.000 = 1.000
        var second = await RequestDiscount(Guid.NewGuid(), 1_000.01m);

        Assert.True(first.IsSuccess);
        Assert.Equal(FinanceErrors.AmountAboveCeiling, second.Error);
        Assert.Single(_repo.Transactions);
    }

    [Fact]
    public async Task KK5_decision_needs_a_different_user_and_excludes_itself_from_the_loss_base()
    {
        _query.NetFlowValue = 10_000m;
        var id = (await RequestDiscount(Guid.NewGuid(), 3_000m)).Value;
        var repeat = await RequestDiscount(id, 3_000m);

        Assert.Equal(id, repeat.Value);
        Assert.Equal(FourEyesDecision.SameUser, (await Decide(id, true, Maker)).Error);
        Assert.Equal(FinanceErrors.AccountTransactionNotFound, (await Decide(Guid.NewGuid(), true, Checker)).Error);
        Assert.True((await Decide(id, true, Checker)).IsSuccess);
        Assert.Equal(id, _query.LastExclude);
        Assert.Equal(3_000m, (await _repo.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Cash, "TRY"));
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await Decide(id, true, Checker)).Error);
    }

    [Fact]
    public async Task KK5_approval_rereads_the_loss_and_refuses_when_the_player_has_won_since()
    {
        _query.NetFlowValue = 10_000m;
        var id = (await RequestDiscount(Guid.NewGuid(), 3_000m)).Value;
        _query.NetFlowValue = 5_000m; // ara dönemde değişti: tavan 1.500

        Assert.Equal(FinanceErrors.AmountAboveCeiling, (await Decide(id, true, Checker)).Error);
        Assert.Equal(0m, (await _repo.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public async Task KK4_cash_out_of_the_discount_cash_balance_pays_from_the_drawer()
    {
        _query.NetFlowValue = 10_000m;
        var id = (await RequestDiscount(Guid.NewGuid(), 3_000m)).Value;
        await Decide(id, true, Checker);

        var paid = await CashOut(Guid.NewGuid(), 3_000m, Instrument.Cash);

        Assert.True(paid.IsSuccess);
        Assert.Equal(7_000m, _shift.Balance(Instrument.Cash, "TRY"));
    }

    [Fact]
    public async Task KK2_KK3_query_handlers_clamp_page_size_and_cap_reconciliation_range()
    {
        var page = await new ListAccountTransactionsHandler(_query).Handle(new ListAccountTransactionsQuery(Tenant, PlayerId, null, null, 5_000), default);
        await new GetReconciliationHandler(_query).Handle(new GetReconciliationQuery(Tenant, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), default);

        Assert.Equal(ListAccountTransactionsHandler.MaxLimit + 1, _query.LastFilter!.Take);
        Assert.Empty(page.Items);
        Assert.Equal(TimeSpan.FromDays(GetReconciliationHandler.MaxDays), _query.LastTo - _query.LastFrom);
    }

    internal sealed class Repo : IPlayerAccountRepository
    {
        private readonly Dictionary<Guid, PlayerAccount> _accounts = [];

        public List<PlayerAccountTransaction> Transactions { get; } = [];

        public Task<PlayerAccount> GetAccount(TenantId tenantId, Guid playerId, CancellationToken ct)
        {
            if (!_accounts.TryGetValue(playerId, out var account))
            {
                account = PlayerAccount.Empty(tenantId, playerId);
                _accounts[playerId] = account;
            }

            return Task.FromResult(account);
        }

        public Task<PlayerAccountTransaction?> GetTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) =>
            Task.FromResult(Transactions.SingleOrDefault(t => t.Id == transactionId));

        public void Add(PlayerAccountTransaction transaction) => Transactions.Add(transaction);
    }

    private sealed class Shifts : IShiftRepository
    {
        public List<CashierShift> Items { get; } = [];

        public Task<CashierShift?> Get(TenantId tenantId, Guid shiftId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(s => s.Id == shiftId));

        public Task<bool> HasOpenShift(TenantId tenantId, UserId cashier, string terminal, CancellationToken ct) => Task.FromResult(false);

        public Task<TransactionLookup?> FindTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) => Task.FromResult<TransactionLookup?>(null);

        public Task<Guid?> FindOpenShiftId(TenantId tenantId, UserId cashier, CancellationToken ct) => Task.FromResult<Guid?>(null);

        public void Add(CashierShift shift) => Items.Add(shift);
    }

    internal sealed class Players : IPlayerStatusQuery
    {
        public bool Restricted { get; set; }

        public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult<PlayerStatusDto?>(playerId == PlayerId ? new PlayerStatusDto(playerId, "P-1", Restricted) : null);
    }

    internal sealed class Policy : IPlayerAccountPolicyProvider
    {
        public Task<PlayerAccountPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(PlayerAccountPolicy.Default);
    }

    private sealed class Exposure : IMarkerExposureQuery
    {
        public decimal Debt { get; set; }

        public Task<decimal> OpenDebt(TenantId tenantId, Guid playerId, string currency, CancellationToken ct) => Task.FromResult(Debt);
    }

    internal sealed class Query : IPlayerAccountQuery
    {
        public decimal TableStock { get; set; } = 1_000_000m;

        public decimal ActorWins { get; set; }

        public UserId? LastActor { get; private set; }

        public Task<decimal> TableChips(TenantId tenantId, string tableCode, string currency, CancellationToken ct) => Task.FromResult(TableStock);

        public Task<decimal> HandWinsBy(TenantId tenantId, UserId actor, string currency, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            LastActor = actor;
            return Task.FromResult(ActorWins);
        }

        public decimal NetFlowValue { get; set; }

        public decimal Discounted { get; set; }

        public Guid? LastExclude { get; private set; }

        public AccountTransactionFilter? LastFilter { get; private set; }

        public DateTimeOffset LastFrom { get; private set; }

        public DateTimeOffset LastTo { get; private set; }

        public Task<IReadOnlyList<DrawerAmount>> Balances(TenantId tenantId, Guid playerId, CancellationToken ct) => Task.FromResult<IReadOnlyList<DrawerAmount>>([]);

        public Task<IReadOnlyList<AccountTransactionView>> List(TenantId tenantId, Guid playerId, AccountTransactionFilter filter, CancellationToken ct)
        {
            LastFilter = filter;
            return Task.FromResult<IReadOnlyList<AccountTransactionView>>([]);
        }

        public Task<AccountFlow> Flow(TenantId tenantId, Guid playerId, string currency, DateTimeOffset from, DateTimeOffset to, Guid? excludeId, CancellationToken ct)
        {
            LastExclude = excludeId;
            return Task.FromResult(new AccountFlow(NetFlowValue, Discounted));
        }

        public Task<AccountReconciliation> Reconcile(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            LastFrom = from;
            LastTo = to;
            return Task.FromResult(new AccountReconciliation(from, to, [], [], true));
        }
    }

    internal sealed class Uow : IFinanceUnitOfWork
    {
        public int Commits { get; private set; }

        public Task Commit(CancellationToken ct)
        {
            Commits++;
            return Task.CompletedTask;
        }
    }

    internal sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => CashierShiftTests.Now;
    }
}
