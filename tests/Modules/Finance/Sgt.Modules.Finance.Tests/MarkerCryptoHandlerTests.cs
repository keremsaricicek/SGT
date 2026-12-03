using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Configuration.Contracts;
using Sgt.Modules.Finance.Application.Crypto;
using Sgt.Modules.Finance.Application.Markers;
using Sgt.Modules.Finance.Application.PlayerAccounts;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 018 işlem akışları: idempotency, kısıt istisnası, onayda yeniden okuma, kripto referansı ve kuru.</summary>
public sealed class MarkerCryptoHandlerTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly Guid PlayerId = CashierShiftTests.Player;
    private static readonly UserId Manager = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));
    private static readonly DateOnly Due = new(2026, 11, 5);

    private readonly Accounts _accounts = new();
    private readonly Markers _markers = new();
    private readonly Purchases _purchases = new();
    private readonly Shifts _shifts = new();
    private readonly Players _players = new();
    private readonly Uow _uow = new();
    private readonly Rates _rates = new();
    private readonly Clock _clock = new();
    private CryptoPolicy _policy = CryptoPolicy.Default;
    private readonly CashierShift _shift = CashierShiftTests.OpenShift();

    public MarkerCryptoHandlerTests() => _shifts.Items.Add(_shift);

    private static AuditContext Cashier() => CashierShiftTests.Audit();

    private static AuditContext By(UserId user) => new(user, "MUDUR-1", ReasonCode.Of("MARKER"), Guid.NewGuid());

    private AccountSession Session() => new(_accounts, _players, _uow);

    private Task<Result<Guid>> RequestMarker(Guid id, decimal amount = 5_000m) =>
        new RequestMarkerHandler(Session(), _markers, _shifts, new MarkerPolicies(), _clock)
            .Handle(new RequestMarkerCommand(Tenant, id, PlayerId, _shift.Id, "TRY", amount, Due, "Kredi", Cashier()), default);

    private Task<Result> DecideMarker(Guid id, bool approve, UserId by) =>
        new DecideMarkerHandler(Session(), _markers, _shifts, new MarkerPolicies(), _clock).Handle(new DecideMarkerCommand(Tenant, id, approve, By(by)), default);

    private Task<Result<MarkerRepaymentResult>> Repay(Guid markerId, Guid repaymentId, decimal amount, Instrument instrument = Instrument.Cash, Guid? shiftId = null) =>
        new RepayMarkerHandler(Session(), _markers, _shifts, _clock).Handle(new RepayMarkerCommand(Tenant, markerId, repaymentId, shiftId ?? _shift.Id, instrument, amount, Cashier()), default);

    private Task<Result<Guid>> RequestCrypto(Guid id, string reference = "TX-1", string currency = "TRY", decimal crypto = 0.01m, decimal rate = 3_000_000m) =>
        new RequestCryptoPurchaseHandler(Session(), _purchases, _shifts, new CryptoPolicies(_policy), new TryValuation(_rates, _clock))
            .Handle(new RequestCryptoPurchaseCommand(Tenant, id, PlayerId, _shift.Id, Instrument.Chips, "btc", reference, crypto, rate, currency, Cashier()), default);

    private Task<Result> DecideCrypto(Guid id, bool approve, UserId by) =>
        new DecideCryptoPurchaseHandler(Session(), _purchases, _shifts, new CryptoPolicies(_policy), new TryValuation(_rates, _clock))
            .Handle(new DecideCryptoPurchaseCommand(Tenant, id, approve, By(by)), default);

    [Fact]
    public async Task KK7_same_marker_request_id_returns_the_first_result_and_a_different_content_is_a_mismatch()
    {
        var id = Guid.NewGuid();
        var first = await RequestMarker(id);
        var again = await RequestMarker(id);
        var other = await RequestMarker(id, 6_000m);

        Assert.Equal(first.Value, again.Value);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, other.Error);
        Assert.Single(_markers.Items);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task KK4_restricted_player_cannot_get_a_marker_but_can_still_repay_it()
    {
        var id = Guid.NewGuid();
        await RequestMarker(id);
        Assert.True((await DecideMarker(id, true, Manager)).IsSuccess);
        _players.Restricted = true;

        Assert.Equal(FinanceErrors.PlayerRestricted, (await RequestMarker(Guid.NewGuid())).Error);
        Assert.True((await Repay(id, Guid.NewGuid(), 1_000m)).IsSuccess);
        Assert.True((await Repay(id, Guid.NewGuid(), 500m, Instrument.Chips)).IsSuccess);
        Assert.Equal(3_500m, _markers.Items.Single().Outstanding);
    }

    [Fact]
    public async Task KK2_approval_rereads_the_restriction_and_reject_stays_free()
    {
        var approve = Guid.NewGuid();
        var reject = Guid.NewGuid();
        await RequestMarker(approve);
        await RequestMarker(reject);
        _players.Restricted = true;

        Assert.Equal(FinanceErrors.PlayerRestricted, (await DecideMarker(approve, true, Manager)).Error);
        Assert.Equal(MarkerStatus.Pending, _markers.Items.Single(m => m.Id == approve).Status);
        Assert.True((await DecideMarker(reject, false, Manager)).IsSuccess);
        Assert.Equal(FinanceErrors.MarkerNotFound, (await DecideMarker(Guid.NewGuid(), true, Manager)).Error);
        Assert.Equal(0m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
    }

    [Fact]
    public async Task KK3_repayment_key_is_idempotent_and_cannot_be_reused_for_another_marker_or_content()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await RequestMarker(first);
        await RequestMarker(second);
        await DecideMarker(first, true, Manager);
        await DecideMarker(second, true, Manager);
        var key = Guid.NewGuid();

        var one = await Repay(first, key, 1_000m);
        var again = await Repay(first, key, 1_000m);
        var otherAmount = await Repay(first, key, 900m);
        var otherMarker = await Repay(second, key, 1_000m);

        Assert.Equal(one.Value.TransactionId, again.Value.TransactionId);
        Assert.Equal(1_000m, again.Value.Amount);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, otherAmount.Error);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, otherMarker.Error);
        Assert.Equal(4_000m, _markers.Items.Single(m => m.Id == first).Outstanding);
        Assert.Equal(FinanceErrors.RepaymentExceedsOutstanding, (await Repay(first, Guid.NewGuid(), 4_000.01m)).Error);
    }

    [Fact]
    public async Task Repeated_repayment_returns_the_stored_outstanding_and_status_and_a_different_shift_is_a_mismatch()
    {
        var id = Guid.NewGuid();
        await RequestMarker(id, 1_000m);
        await DecideMarker(id, true, Manager);
        var first = Guid.NewGuid();
        var one = await Repay(id, first, 400m);
        var two = await Repay(id, Guid.NewGuid(), 600m);
        var again = await Repay(id, first, 400m);
        var otherShift = await Repay(id, first, 400m, shiftId: Guid.NewGuid());

        Assert.Equal(600m, one.Value.Outstanding);
        Assert.Equal("Open", one.Value.Status);
        Assert.Equal(0m, two.Value.Outstanding);
        Assert.Equal("Settled", two.Value.Status);
        Assert.Equal(600m, again.Value.Outstanding); // marker şimdi kapanmış olsa da ilk cevap saklanan değerdir
        Assert.Equal("Open", again.Value.Status);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, otherShift.Error);
    }

    [Fact]
    public async Task Crypto_rate_must_stay_within_the_reference_rate_at_request_and_at_approval()
    {
        // Piyasa ~3.000.000 iken 90.000.000 girilmesi (finans denetimi bulgu 1).
        Assert.Equal(FinanceErrors.RateDeviation, (await RequestCrypto(Guid.NewGuid(), "TX-A", rate: 90_000_000m, crypto: 0.001m)).Error);
        var id = Guid.NewGuid();
        Assert.True((await RequestCrypto(id, "TX-B", rate: 3_100_000m)).IsSuccess);

        // Onay anında referans (piyasa) kuru değişti: onay reddedilir, kayıt beklemede kalır, hesaba chip girmez.
        _policy = _policy with { ReferenceRatesTry = new Dictionary<string, decimal> { ["BTC"] = 2_000_000m } };
        Assert.Equal(FinanceErrors.RateDeviation, (await DecideCrypto(id, true, Manager)).Error);
        Assert.True(_purchases.Items.Single().Decision.IsPending);
        Assert.Equal(0m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
        Assert.True((await DecideCrypto(id, false, Manager)).IsSuccess); // red her zaman serbest

        _policy = CryptoPolicy.Default;
        var id2 = Guid.NewGuid();
        Assert.True((await RequestCrypto(id2, "TX-C", rate: 3_100_000m)).IsSuccess);
        Assert.True((await DecideCrypto(id2, true, Manager)).IsSuccess);
    }

    [Fact]
    public async Task Crypto_reference_is_normalized_so_a_different_case_is_a_duplicate()
    {
        Assert.True((await RequestCrypto(Guid.NewGuid(), "tx-abc")).IsSuccess);
        Assert.Equal("TX-ABC", _purchases.Items.Single().TxReference);
        Assert.Equal(FinanceErrors.DuplicateCryptoReference, (await RequestCrypto(Guid.NewGuid(), "  TX-aBc ")).Error);
    }

    [Fact]
    public async Task KK5_crypto_request_rejects_duplicate_network_reference_and_restricted_player_and_missing_rate()
    {
        var id = Guid.NewGuid();
        Assert.True((await RequestCrypto(id)).IsSuccess);
        Assert.Equal((await RequestCrypto(id)).Value, id);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, (await RequestCrypto(id, reference: "TX-9")).Error);
        Assert.Equal(FinanceErrors.DuplicateCryptoReference, (await RequestCrypto(Guid.NewGuid())).Error);
        Assert.Equal(FinanceErrors.RateUnavailable, (await RequestCrypto(Guid.NewGuid(), "TX-2", "EUR")).Error);
        _rates.Buy = 40m;
        // Kur bulundu; çekmecede EUR chip yok, bu yüzden kuru geçen istek çekmece kontrolünde durur.
        Assert.Equal(FinanceErrors.InsufficientDrawer, (await RequestCrypto(Guid.NewGuid(), "TX-2", "EUR", 0.01m, 75_000m)).Error);
        Assert.Equal(400m, (await new TryValuation(_rates, _clock).ToTry(Tenant, "EUR", 10m, default)).Value);
        _players.Restricted = true;
        Assert.Equal(FinanceErrors.PlayerRestricted, (await RequestCrypto(Guid.NewGuid(), "TX-3")).Error);
    }

    [Fact]
    public async Task KK6_crypto_approval_credits_chips_rereads_rate_and_restriction_and_the_player_flow_counts_it()
    {
        var id = Guid.NewGuid();
        await RequestCrypto(id);
        _rates.Buy = 0m;
        _players.Restricted = true;
        Assert.Equal(FinanceErrors.PlayerRestricted, (await DecideCrypto(id, true, Manager)).Error);
        _players.Restricted = false;

        Assert.Equal(FourEyesDecision.SameUser, (await new DecideCryptoPurchaseHandler(Session(), _purchases, _shifts, new CryptoPolicies(_policy), new TryValuation(_rates, _clock))
            .Handle(new DecideCryptoPurchaseCommand(Tenant, id, true, Cashier()), default)).Error);
        Assert.True((await DecideCrypto(id, true, Manager)).IsSuccess);
        Assert.Equal(30_000m, (await _accounts.GetAccount(Tenant, PlayerId, default)).Balance(Instrument.Chips, "TRY"));
        Assert.Equal(30_000m, _purchases.Items.Single().ApprovedTryEquivalent);
        Assert.Equal(AccountTransactionKind.CryptoPurchase, _accounts.Transactions.Single().Kind);
    }

    private sealed class Accounts : IPlayerAccountRepository
    {
        private readonly Dictionary<Guid, PlayerAccount> _items = [];

        public List<PlayerAccountTransaction> Transactions { get; } = [];

        public Task<PlayerAccount> GetAccount(TenantId tenantId, Guid playerId, CancellationToken ct)
        {
            if (!_items.TryGetValue(playerId, out var account))
            {
                _items[playerId] = account = PlayerAccount.Empty(tenantId, playerId);
            }

            return Task.FromResult(account);
        }

        public Task<PlayerAccountTransaction?> GetTransaction(TenantId tenantId, Guid transactionId, CancellationToken ct) =>
            Task.FromResult(Transactions.SingleOrDefault(t => t.Id == transactionId));

        public void Add(PlayerAccountTransaction transaction) => Transactions.Add(transaction);
    }

    private sealed class Markers : IMarkerRepository
    {
        public List<Marker> Items { get; } = [];

        public Task<Marker?> Get(TenantId tenantId, Guid markerId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(m => m.Id == markerId));

        public Task<bool> RepaymentKeyUsed(TenantId tenantId, Guid repaymentId, CancellationToken ct) =>
            Task.FromResult(Items.Any(m => m.FindRepayment(repaymentId) is not null));

        public void Add(Marker marker) => Items.Add(marker);
    }

    private sealed class Purchases : ICryptoPurchaseRepository
    {
        public List<CryptoPurchase> Items { get; } = [];

        public Task<CryptoPurchase?> Get(TenantId tenantId, Guid purchaseId, CancellationToken ct) => Task.FromResult(Items.SingleOrDefault(p => p.Id == purchaseId));

        public Task<bool> ReferenceExists(TenantId tenantId, string network, string txReference, CancellationToken ct) =>
            Task.FromResult(Items.Any(p => p.Network == network && p.TxReference == txReference));

        public void Add(CryptoPurchase purchase) => Items.Add(purchase);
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

    private sealed class Players : IPlayerStatusQuery
    {
        public bool Restricted { get; set; }

        public Task<PlayerStatusDto?> GetStatus(TenantId tenantId, Guid playerId, CancellationToken ct) =>
            Task.FromResult<PlayerStatusDto?>(playerId == PlayerId ? new PlayerStatusDto(playerId, "P-1", Restricted) : null);
    }

    private sealed class MarkerPolicies : IMarkerPolicyProvider
    {
        public Task<MarkerPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(MarkerPolicy.Default);
    }

    private sealed class CryptoPolicies(CryptoPolicy policy) : ICryptoPolicyProvider
    {
        public Task<CryptoPolicy> Get(TenantId tenantId, CancellationToken ct) => Task.FromResult(policy);
    }

    private sealed class Rates : IExchangeRateQuery
    {
        public decimal Buy { get; set; }

        public Task<ExchangeRateDto?> RateAt(TenantId tenantId, string currency, DateTimeOffset at, CancellationToken ct) =>
            Task.FromResult<ExchangeRateDto?>(Buy > 0m ? new ExchangeRateDto(currency, Buy, Buy, at) : null);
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
