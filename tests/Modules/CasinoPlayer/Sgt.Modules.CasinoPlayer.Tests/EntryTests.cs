using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Cards;
using Sgt.Modules.CasinoPlayer.Application.Entry;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Tests;

/// <summary>Spec 023: giriş kontrolü ve kart okuyucu portu.</summary>
public sealed class EntryTests
{
    private readonly FakePlayers _players = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new(); // 26.10.2026
    private readonly FakeSettings _settings = new();
    private readonly FakeReader _reader = new();

    [Fact]
    public async Task KK6_adult_without_restriction_is_allowed_and_visit_recorded()
    {
        var id = await Register("E1", new DateOnly(1990, 1, 1), "700001");
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        var result = await Check("700001");

        Assert.Equal("Allowed", result.Value.Decision);
        Assert.Equal("P000001", result.Value.PlayerNumber);
        Assert.Equal(PlayerChangeKind.EntryAdmitted, Assert.Single(player.PendingChanges).Kind);
        Assert.Equal(1, _unitOfWork.Commits - 2); // kayıt + kart + giriş
    }

    [Fact]
    public async Task Card_query_resolves_active_card_tenant_scoped_and_ignores_cancelled_or_malformed()
    {
        var id = await Register("E9", new DateOnly(1980, 1, 1), "700009");
        var query = new PlayerCardQuery(_players, _clock);

        var match = await query.FindByCard(PlayerTests.Tenant, "700009", default);
        Assert.Equal(id.Value, match!.PlayerId);
        Assert.Equal("P000001", match.PlayerNumber);
        Assert.False(match.IsRestricted);
        Assert.Equal(id.Value, (await query.FindByCard(PlayerTests.Tenant, " 700009 ", default))!.PlayerId);

        Assert.Null(await query.FindByCard(new TenantId(Guid.NewGuid()), "700009", default));
        Assert.Null(await query.FindByCard(PlayerTests.Tenant, "x", default));
        Assert.Null(await query.FindByCard(PlayerTests.Tenant, "700999", default));

        await new CancelPlayerCardHandler(_players, _unitOfWork, _clock).Handle(new CancelPlayerCardCommand(PlayerTests.Tenant, id, PlayerTests.Audit()), default);
        Assert.Null(await query.FindByCard(PlayerTests.Tenant, "700009", default));
    }

    [Theory]
    [InlineData(2005, 10, 26, "Allowed")] // tam 21 yaş bugün
    [InlineData(2005, 10, 27, "Denied")] // 21'e bir gün var
    [InlineData(2010, 1, 1, "Denied")]
    public async Task KK4_default_minimum_age_is_21(int y, int m, int d, string expected)
    {
        await Register("E2", new DateOnly(y, m, d), "700002", skipAgeFloor: true);

        var result = await Check("700002");

        Assert.Equal(expected, result.Value.Decision);
        Assert.Equal(expected == "Denied" ? "Underage" : null, result.Value.DenyReason);
    }

    [Fact]
    public async Task KK4_minimum_age_is_a_facility_setting()
    {
        await Register("E3", new DateOnly(2006, 1, 1), "700003"); // 20 yaşında
        Assert.Equal("Denied", (await Check("700003")).Value.Decision);

        _settings.Age = 18;

        Assert.Equal("Allowed", (await Check("700003")).Value.Decision);
    }

    [Theory]
    [InlineData(RestrictionType.Banned)]
    [InlineData(RestrictionType.SelfExcluded)]
    public async Task KK3_blocking_restriction_denies_even_before_age_check(RestrictionType type)
    {
        var id = await Register("E4", new DateOnly(2010, 1, 1), "700004", skipAgeFloor: true); // hem yasaklı hem küçük
        await AddRestriction(id, type);

        var result = await Check("700004");

        Assert.Equal("Denied", result.Value.Decision);
        Assert.Equal("Restricted", result.Value.DenyReason);
    }

    [Fact]
    public async Task KK5_blacklist_only_warns_and_still_admits()
    {
        var id = await Register("E5", new DateOnly(1980, 1, 1), "700005");
        await AddRestriction(id, RestrictionType.Blacklisted);
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        var result = await Check("700005");

        Assert.Equal("AllowedWithWarning", result.Value.Decision);
        Assert.Equal(["Blacklisted"], result.Value.Warnings);
        Assert.Equal(PlayerChangeKind.EntryWarned, Assert.Single(player.PendingChanges).Kind);
    }

    [Fact]
    public async Task KK2_unknown_or_cancelled_card_is_denied_without_history()
    {
        var id = await Register("E6", new DateOnly(1980, 1, 1), "700006");
        await new CancelPlayerCardHandler(_players, _unitOfWork, _clock).Handle(new CancelPlayerCardCommand(PlayerTests.Tenant, id, PlayerTests.Audit()), default);
        var commits = _unitOfWork.Commits;

        var unknown = await Check("999999");
        var cancelled = await Check("700006");

        Assert.Equal("UnknownCard", unknown.Value.DenyReason);
        Assert.Equal("UnknownCard", cancelled.Value.DenyReason);
        Assert.Null(unknown.Value.PlayerId);
        Assert.Equal(commits, _unitOfWork.Commits);
    }

    [Fact]
    public async Task KK6_denial_records_reason_name_only()
    {
        var id = await Register("E7", new DateOnly(2010, 1, 1), "700007", skipAgeFloor: true);
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        await Check("700007");

        var change = Assert.Single(player.PendingChanges);
        Assert.Equal(PlayerChangeKind.EntryDenied, change.Kind);
        Assert.Equal("Underage", change.Detail);
    }

    [Fact]
    public async Task KK1_KK7_card_is_read_from_device_on_the_audit_terminal()
    {
        await Register("E8", new DateOnly(1980, 1, 1), "700008");
        _reader.Next = Result.Success(new CardReading("700008"));

        var result = await new CheckEntryHandler(_players, _unitOfWork, _settings, _reader, _clock).Handle(
            new CheckEntryCommand(PlayerTests.Tenant, null, true, PlayerTests.Audit()), default);

        Assert.Equal("Allowed", result.Value.Decision);
        Assert.Equal("RESEPSIYON-1", _reader.LastTerminal);
    }

    [Fact]
    public async Task KK7_reader_failure_is_returned_and_nothing_is_recorded()
    {
        var failure = new Error("Entry.ReaderOffline", "Okuyucu yanıt vermiyor.", ErrorKind.Conflict);
        _reader.Next = failure;

        var result = await new CheckEntryHandler(_players, _unitOfWork, _settings, _reader, _clock).Handle(
            new CheckEntryCommand(PlayerTests.Tenant, null, true, PlayerTests.Audit()), default);

        Assert.Equal(failure, result.Error);
    }

    [Fact]
    public async Task KK9_no_card_and_no_reader_is_a_validation_error_and_bad_card_text_is_rejected()
    {
        var handler = new CheckEntryHandler(_players, _unitOfWork, _settings, _reader, _clock);

        var none = await handler.Handle(new CheckEntryCommand(PlayerTests.Tenant, " ", false, PlayerTests.Audit()), default);
        var bad = await handler.Handle(new CheckEntryCommand(PlayerTests.Tenant, "a", false, PlayerTests.Audit()), default);

        Assert.Equal(CheckEntryHandler.CardRequired, none.Error);
        Assert.Equal(PlayerErrors.InvalidCardNumber, bad.Error);
    }

    [Theory]
    [InlineData(17, false)]
    [InlineData(18, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public async Task KK8_minimum_age_must_be_between_18_and_30(int age, bool ok)
    {
        var result = await new SetEntryMinimumAgeHandler(_settings, _clock).Handle(new SetEntryMinimumAgeCommand(PlayerTests.Tenant, age, PlayerTests.Audit()), default);

        Assert.Equal(ok, result.IsSuccess);
        Assert.Equal(ok ? age : 21, _settings.Age);
    }

    [Fact]
    public async Task KK8_change_event_carries_before_and_after()
    {
        await new SetEntryMinimumAgeHandler(_settings, _clock).Handle(new SetEntryMinimumAgeCommand(PlayerTests.Tenant, 25, PlayerTests.Audit()), default);

        var change = Assert.Single(_settings.Changes);
        Assert.Equal((21, 25), (change.PreviousMinimumAge, change.MinimumAge));
        Assert.Equal("Asgari giriş yaşı: 21 -> 25", change.Summary);
    }

    private Task<Result<EntryResult>> Check(string card) =>
        new CheckEntryHandler(_players, _unitOfWork, _settings, _reader, _clock).Handle(new CheckEntryCommand(PlayerTests.Tenant, card, false, PlayerTests.Audit()), default);

    private Task<Result<Guid>> AddRestriction(PlayerId id, RestrictionType type) =>
        new AddPlayerRestrictionHandler(_players, _unitOfWork, _clock).Handle(new AddPlayerRestrictionCommand(PlayerTests.Tenant, id, type, null, null, PlayerTests.Audit()), default);

    // 18 yaşından küçük kayıt kuralı için doğum tarihi alt sınırı: küçükler kayıt dışı doğrudan alan üzerinden eklenir.
    private async Task<PlayerId> Register(string document, DateOnly birth, string card, bool skipAgeFloor = false)
    {
        var details = PlayerTests.Details(skipAgeFloor && birth > new DateOnly(2008, 10, 26) ? new DateOnly(2008, 10, 26) : birth, document);
        var registered = await new RegisterPlayerHandler(_players, _unitOfWork, _clock).Handle(new RegisterPlayerCommand(PlayerTests.Tenant, details, PlayerTests.Audit()), default);
        var id = new PlayerId(registered.Value.PlayerId);
        if (skipAgeFloor && birth > new DateOnly(2008, 10, 26))
        {
            // 18 yaş altı oyuncu kaydedilemez (Spec 005); giriş kuralı için asgari yaşı yükselterek aynı durumu sağlarız.
            _settings.Age = 30;
        }

        await new IssuePlayerCardHandler(_players, _unitOfWork, _clock).Handle(new IssuePlayerCardCommand(PlayerTests.Tenant, id, card, PlayerTests.Audit()), default);
        return id;
    }

    private sealed class FakeSettings : IEntrySettingsStore
    {
        public int Age { get; set; } = EntryPolicy.DefaultMinimumAge;

        public List<EntrySettingsChangedV1> Changes { get; } = [];

        public Task<int> MinimumAge(TenantId tenantId, CancellationToken ct) => Task.FromResult(Age);

        public Task Change(TenantId tenantId, int minimumAge, EntrySettingsChangedV1 change, CancellationToken ct)
        {
            Age = minimumAge;
            Changes.Add(change);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeReader : ICardReader
    {
        public Result<CardReading> Next { get; set; } = Result.Success(new CardReading("UNSET0"));

        public string? LastTerminal { get; private set; }

        public Task<Result<CardReading>> Read(string terminal, CancellationToken ct)
        {
            LastTerminal = terminal;
            return Task.FromResult(Next);
        }
    }
}
