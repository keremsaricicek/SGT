using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Application.Settings;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Tests;

/// <summary>Spec 019 KK4: tesis ayarı önerisi dört gözlü, doğrulanmış, sürümlü ve idempotent.</summary>
public sealed class FacilitySettingTests
{
    private static readonly TenantId Tenant = CashierShiftTests.Tenant;
    private static readonly UserId Proposer = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    private static readonly UserId Approver = new(Guid.Parse("00000000-0000-0000-0000-0000000000b2"));
    private static readonly DateTimeOffset Now = CashierShiftTests.Now;

    private readonly Repo _repo = new();
    private readonly Uow _uow = new();

    public static TheoryData<FacilityPolicyScope> Scopes => new(Enum.GetValues<FacilityPolicyScope>());

    [Theory]
    [MemberData(nameof(Scopes))]
    public void Every_scope_default_document_round_trips_and_is_valid(FacilityPolicyScope scope)
    {
        var definition = PolicyCatalog.For(scope);

        var normalized = definition.Normalize(definition.DefaultDocument);

        Assert.True(normalized.IsSuccess, normalized.IsFailure ? normalized.Error.Message : string.Empty);
        Assert.Equal(definition.DefaultDocument, normalized.Value);
    }

    [Fact]
    public void Default_documents_deserialize_to_the_same_policy_values()
    {
        var vault = PolicyJson.Parse<VaultPolicy>(PolicyCatalog.For(FacilityPolicyScope.Vault).DefaultDocument)!;
        var crypto = PolicyJson.Parse<CryptoPolicy>(PolicyCatalog.For(FacilityPolicyScope.Crypto).DefaultDocument)!;
        var account = PolicyJson.Parse<PlayerAccountPolicy>(PolicyCatalog.For(FacilityPolicyScope.PlayerAccount).DefaultDocument)!;

        Assert.Equal(VaultPolicy.Default.SingleOperationCeiling["EUR"], vault.SingleOperationCeiling["EUR"]);
        Assert.Equal(CryptoPolicy.Default.Networks.Count, crypto.Networks.Count);
        Assert.Equal(5m, crypto.MaxRateDeviationPercent);
        Assert.Equal(30m, account.DiscountCeilingPercent);
    }

    [Theory]
    [InlineData(FacilityPolicyScope.PlayerAccount, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"discountCeilingPercent":101,"handWinDailyWarning":{"TRY":1,"EUR":1,"GBP":1,"USD":1}}""")]
    [InlineData(FacilityPolicyScope.PlayerAccount, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1},"discountCeilingPercent":30,"handWinDailyWarning":{"TRY":1,"EUR":1,"GBP":1,"USD":1}}""")]
    [InlineData(FacilityPolicyScope.PlayerAccount, """{"singleOperationCeiling":{"TRY":0,"EUR":1,"GBP":1,"USD":1},"discountCeilingPercent":30,"handWinDailyWarning":{"TRY":1,"EUR":1,"GBP":1,"USD":1}}""")]
    [InlineData(FacilityPolicyScope.Marker, """{"singleMarkerCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"maxTermDays":0}""")]
    [InlineData(FacilityPolicyScope.Marker, """{"singleMarkerCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"maxTermDays":30,"typo":1}""")]
    [InlineData(FacilityPolicyScope.Crypto, """{"networks":["BTC"],"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"referenceRatesTry":{"ETH":5},"maxRateDeviationPercent":5}""")]
    [InlineData(FacilityPolicyScope.Crypto, """{"networks":["BTC"],"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"referenceRatesTry":{"BTC":5},"maxRateDeviationPercent":0}""")]
    [InlineData(FacilityPolicyScope.CompPayout, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"approvalThresholdTry":-1,"dailyUserLimitTry":10}""")]
    [InlineData(FacilityPolicyScope.CompPayout, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"approvalThresholdTry":1000000000000,"dailyUserLimitTry":10}""")] // üst sınır (F7)
    [InlineData(FacilityPolicyScope.CompPayout, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"approvalThresholdTry":10,"dailyUserLimitTry":1000000000000}""")]
    [InlineData(FacilityPolicyScope.Vault, """{"singleOperationCeiling":{"TRY":1000000000000,"EUR":1,"GBP":1,"USD":1},"externalApprovalThreshold":{"TRY":0,"EUR":0,"GBP":0,"USD":0}}""")]
    [InlineData(FacilityPolicyScope.PlayerAccount, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"discountCeilingPercent":30,"handWinDailyWarning":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"maxHandMultiple":0}""")]
    [InlineData(FacilityPolicyScope.PlayerAccount, """{"singleOperationCeiling":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"discountCeilingPercent":30,"handWinDailyWarning":{"TRY":1,"EUR":1,"GBP":1,"USD":1},"maxHandMultiple":100000}""")]
    [InlineData(FacilityPolicyScope.Vault, "not json")]
    [InlineData(FacilityPolicyScope.Vault, "[]")]
    public void Invalid_documents_are_rejected(FacilityPolicyScope scope, string document)
    {
        var result = PolicyCatalog.For(scope).Normalize(document);

        Assert.True(result.IsFailure);
        Assert.Equal("Finance.InvalidSetting", result.Error.Code);
    }

    [Fact]
    public async Task Propose_is_idempotent_and_a_different_document_under_the_same_key_is_a_mismatch()
    {
        var id = Guid.NewGuid();
        var first = await Propose(id, MarkerDoc(45));
        var again = await Propose(id, MarkerDoc(45));
        var other = await Propose(id, MarkerDoc(30));

        Assert.Equal(first.Value, again.Value);
        Assert.Equal(FinanceErrors.DuplicateKeyMismatch, other.Error);
        Assert.Single(_repo.Items);
        Assert.Equal(1, _uow.Commits);
    }

    [Fact]
    public async Task Propose_requires_note_and_valid_document()
    {
        Assert.Equal(FinanceErrors.SettingNoteRequired, (await Propose(Guid.NewGuid(), MarkerDoc(45), note: " ")).Error);
        Assert.Equal("Finance.InvalidSetting", (await Propose(Guid.NewGuid(), MarkerDoc(0))).Error.Code);
        Assert.Empty(_repo.Items);
    }

    [Fact]
    public async Task Approval_needs_a_different_user_and_adds_the_next_version_once()
    {
        var id = (await Propose(Guid.NewGuid(), MarkerDoc(45))).Value;

        Assert.Equal(FourEyesDecision.SameUser, (await Decide(id, true, Proposer)).Error);
        Assert.True((await Decide(id, true, Approver)).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await Decide(id, true, Approver)).Error);

        var proposal = _repo.Items.Single();
        Assert.Equal(1, proposal.ResultVersion);
        Assert.Contains(proposal.PendingChanges, c => c is { Kind: SettingChangeKind.Approved, ResultVersion: 1 });
        Assert.Equal(FinanceErrors.SettingNotFound, (await Decide(Guid.NewGuid(), true, Approver)).Error);
    }

    [Fact]
    public async Task A_proposal_made_against_an_older_version_cannot_be_approved()
    {
        var first = (await Propose(Guid.NewGuid(), MarkerDoc(45))).Value;
        var stale = (await Propose(Guid.NewGuid(), MarkerDoc(50))).Value;
        await Decide(first, true, Approver);
        _repo.Query.Version = 1; // ilk onaydan sonra yürürlükteki sürüm

        Assert.Equal(FinanceErrors.SettingChanged, (await Decide(stale, true, Approver)).Error);
        Assert.True((await Decide(stale, false, Approver)).IsSuccess); // reddetmek serbest
    }

    private static string MarkerDoc(int days) =>
        $$"""{"singleMarkerCeiling":{"TRY":1000000,"EUR":30000,"GBP":30000,"USD":30000},"maxTermDays":{{days}}}""";

    private Task<Result<Guid>> Propose(Guid id, string document, string note = "Vade kısaltma") =>
        new ProposeSettingHandler(_repo, _repo.Query, _uow, new Clock()).Handle(
            new ProposeSettingCommand(Tenant, id, FacilityPolicyScope.Marker, document, note, CashierShiftTests.Audit(Proposer)), default);

    private Task<Result> Decide(Guid id, bool approve, UserId by) =>
        new DecideSettingHandler(_repo, _repo.Query, _uow, new Clock()).Handle(new DecideSettingCommand(Tenant, id, approve, CashierShiftTests.Audit(by)), default);

    private sealed class Repo : IFacilitySettingRepository
    {
        public List<FacilitySettingProposal> Items { get; } = [];

        public Queries Query { get; } = new();

        public Task<FacilitySettingProposal?> GetProposal(TenantId tenantId, Guid proposalId, CancellationToken ct) =>
            Task.FromResult(Items.SingleOrDefault(p => p.Id == proposalId));

        public void Add(FacilitySettingProposal proposal) => Items.Add(proposal);
    }

    private sealed class Queries : IFacilitySettingQuery
    {
        public int Version { get; set; }

        public Task<int> CurrentVersion(TenantId tenantId, FacilityPolicyScope scope, CancellationToken ct) => Task.FromResult(Version);

        public Task<IReadOnlyList<SettingVersionRecord>> Current(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<SettingVersionRecord>>([]);

        public Task<IReadOnlyList<SettingProposalView>> ListProposals(TenantId tenantId, SettingProposalFilter filter, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SettingProposalView>>([]);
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
        public DateTimeOffset UtcNow => Now;
    }
}
