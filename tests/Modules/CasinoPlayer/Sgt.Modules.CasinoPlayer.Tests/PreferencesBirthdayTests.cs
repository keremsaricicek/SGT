using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Birthdays;
using Sgt.Modules.CasinoPlayer.Application.Preferences;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Tests;

/// <summary>Spec 026: tercih kartı ve doğum günü.</summary>
public sealed class PreferencesBirthdayTests
{
    private readonly FakePlayers _players = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new(); // 26.10.2026 12:00 UTC

    [Fact]
    public async Task KK1_KK2_preferences_are_trimmed_stored_and_read_back()
    {
        var id = await Register("P1", new DateOnly(1990, 1, 1));
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        var update = await new UpdatePlayerPreferencesHandler(_players, _unitOfWork, _clock).Handle(
            new UpdatePlayerPreferencesCommand(PlayerTests.Tenant, id, new PlayerPreferences("  Viski ", " ", "Ayşe", SmokingPreference.NonSmoker, " sessiz masa "), PlayerTests.Audit()), default);
        var view = await new GetPlayerPreferencesHandler(_players).Handle(new GetPlayerPreferencesQuery(PlayerTests.Tenant, id), default);

        Assert.True(update.IsSuccess);
        Assert.Equal(new PreferencesView("Viski", null, "Ayşe", "NonSmoker", "sessiz masa"), view.Value);
        var change = Assert.Single(player.PendingChanges);
        Assert.Equal(PlayerChangeKind.PreferencesUpdated, change.Kind);
        Assert.Equal(string.Empty, change.Detail);
    }

    [Fact]
    public async Task KK1_too_long_values_and_unknown_smoking_value_are_rejected()
    {
        var id = await Register("P2", new DateOnly(1990, 1, 1));
        var handler = new UpdatePlayerPreferencesHandler(_players, _unitOfWork, _clock);

        var longDrink = await handler.Handle(new UpdatePlayerPreferencesCommand(PlayerTests.Tenant, id, PlayerPreferences.Empty with { Drink = new string('a', 101) }, PlayerTests.Audit()), default);
        var longNote = await handler.Handle(new UpdatePlayerPreferencesCommand(PlayerTests.Tenant, id, PlayerPreferences.Empty with { Notes = new string('a', 301) }, PlayerTests.Audit()), default);
        var badEnum = await handler.Handle(new UpdatePlayerPreferencesCommand(PlayerTests.Tenant, id, PlayerPreferences.Empty with { Smoking = (SmokingPreference)9 }, PlayerTests.Audit()), default);

        Assert.Equal(PlayerErrors.PreferencesInvalid, longDrink.Error);
        Assert.Equal(PlayerErrors.PreferencesInvalid, longNote.Error);
        Assert.Equal(PlayerErrors.PreferencesInvalid, badEnum.Error);
        Assert.Equal(PlayerPreferences.Empty, (await _players.Get(PlayerTests.Tenant, id, default))!.Preferences);
    }

    [Fact]
    public async Task KK4_publish_emits_one_event_per_birthday_player_with_host()
    {
        var host = Guid.NewGuid();
        var today = await Register("B1", new DateOnly(1985, 10, 26));
        await Register("B2", new DateOnly(1985, 10, 27));
        await new Hosts_(_players, _unitOfWork, _clock).Assign(today, host);
        var journal = Journal();

        var result = await Publish(journal, new DateOnly(2026, 10, 26));

        Assert.Equal(1, result.Value.Published);
        var e = Assert.Single(journal.Published);
        Assert.Equal(today.Value, e.PlayerId);
        Assert.Equal(host, e.HostUserId);
        Assert.Equal(new DateOnly(2026, 10, 26), e.Date);
    }

    [Fact]
    public async Task KK5_event_id_is_deterministic_and_rerun_publishes_nothing_new()
    {
        await Register("B3", new DateOnly(1985, 10, 26));
        var journal = Journal();

        var first = await Publish(journal, new DateOnly(2026, 10, 26));
        var second = await Publish(journal, new DateOnly(2026, 10, 26));

        Assert.Equal(1, first.Value.Published);
        Assert.Equal(0, second.Value.Published);
        Assert.Equal(1, second.Value.AlreadyPublished);
        Assert.Single(journal.Published);
        var e = journal.Published[0];
        Assert.Equal(e.EventId, PublishBirthdaysHandler.EventIdFor(PlayerTests.Tenant, e.PlayerId, 2026));
        Assert.NotEqual(e.EventId, PublishBirthdaysHandler.EventIdFor(PlayerTests.Tenant, e.PlayerId, 2027));
    }

    [Theory]
    [InlineData(2026, 2, 28, true)] // artık olmayan yıl: 29 Şubat doğumlu 28'inde
    [InlineData(2026, 3, 1, false)]
    [InlineData(2028, 2, 28, false)] // artık yıl: 29'unda
    [InlineData(2028, 2, 29, true)]
    public void KK4_leap_day_birthday_rule(int year, int month, int day, bool expected) =>
        Assert.Equal(expected, BirthdayRule.Matches(new DateOnly(1992, 2, 29), new DateOnly(year, month, day)));

    [Fact]
    public void KK4_ordinary_birthday_matches_only_its_own_day() =>
        Assert.True(BirthdayRule.Matches(new DateOnly(1990, 5, 1), new DateOnly(2026, 5, 1)) && !BirthdayRule.Matches(new DateOnly(1990, 5, 1), new DateOnly(2026, 5, 2)));

    [Fact]
    public async Task KK7_future_and_too_old_dates_are_rejected()
    {
        var journal = Journal();

        Assert.Equal(PublishBirthdaysHandler.DateNotAllowed, (await Publish(journal, new DateOnly(2026, 10, 27))).Error);
        Assert.Equal(PublishBirthdaysHandler.DateNotAllowed, (await Publish(journal, new DateOnly(2025, 10, 1))).Error);
        Assert.Empty(journal.Published);
    }

    [Fact]
    public async Task KK3_upcoming_lists_days_in_order_without_birth_year_and_bounds_range()
    {
        await Register("U1", new DateOnly(1980, 10, 28));
        await Register("U2", new DateOnly(1999, 10, 26));
        await Register("U3", new DateOnly(1999, 12, 25)); // 31 gün dışı
        var handler = new ListUpcomingBirthdaysHandler(Journal(), new FakeUserNames());

        var journal = Journal();
        handler = new ListUpcomingBirthdaysHandler(journal, new FakeUserNames());
        var list = await handler.Handle(new ListUpcomingBirthdaysQuery(PlayerTests.Tenant, new DateOnly(2026, 10, 26), 7), default);
        Assert.Equal(1, journal.RangeCalls); // V6: gün başına sorgu yok, tek aralık sorgusu
        var bad = await handler.Handle(new ListUpcomingBirthdaysQuery(PlayerTests.Tenant, new DateOnly(2026, 10, 26), 32), default);

        Assert.Equal([new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 28)], list.Value.Select(b => b.Date));
        Assert.Equal(ListUpcomingBirthdaysHandler.InvalidRange, bad.Error);
    }

    [Fact]
    public async Task KK3_upcoming_carries_host_display_name_when_host_exists_and_null_otherwise()
    {
        var host = new UserId(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
        var withHost = await Register("U4", new DateOnly(1980, 10, 26));
        await Register("U5", new DateOnly(1981, 10, 26));
        await new Hosts_(_players, _unitOfWork, _clock).Assign(withHost, host.Value);
        var handler = new ListUpcomingBirthdaysHandler(Journal(), new FakeUserNames().Add(host, "Ayşe Host"));

        var list = (await handler.Handle(new ListUpcomingBirthdaysQuery(PlayerTests.Tenant, new DateOnly(2026, 10, 26), 1), default)).Value;

        Assert.Equal("Ayşe Host", Assert.Single(list, b => b.PlayerId == withHost.Value).HostName);
        Assert.Null(Assert.Single(list, b => b.HostUserId is null).HostName);
    }

    [Fact]
    public async Task KK6_event_carries_no_personal_data()
    {
        await Register("B4", new DateOnly(1985, 10, 26));
        var journal = Journal();
        await Publish(journal, new DateOnly(2026, 10, 26));

        var names = typeof(PlayerBirthdayV1).GetProperties().Select(p => p.Name).ToList();

        Assert.DoesNotContain(names, n => n.Contains("Name", StringComparison.Ordinal) && n != "PlayerNumber" || n.Contains("Birth", StringComparison.Ordinal) && n != "Date");
    }

    private FakeJournal Journal() => new(_players);

    private Task<Result<BirthdaysPublished>> Publish(FakeJournal journal, DateOnly date) =>
        new PublishBirthdaysHandler(journal, _clock).Handle(new PublishBirthdaysCommand(PlayerTests.Tenant, date, PlayerTests.Audit()), default);

    private async Task<PlayerId> Register(string document, DateOnly birth) =>
        new((await new RegisterPlayerHandler(_players, _unitOfWork, _clock).Handle(
            new RegisterPlayerCommand(PlayerTests.Tenant, PlayerTests.Details(birth, document), PlayerTests.Audit()), default)).Value.PlayerId);

    private sealed class Hosts_(FakePlayers players, FakeUnitOfWork unitOfWork, FakeClock clock)
    {
        public Task<Result> Assign(PlayerId id, Guid host) =>
            new Application.Hosts.AssignPlayerHostHandler(players, unitOfWork, clock).Handle(
                new Application.Hosts.AssignPlayerHostCommand(PlayerTests.Tenant, id, new UserId(host), PlayerTests.Audit()), default);
    }

    private sealed class FakeJournal(FakePlayers players) : IBirthdayJournal
    {
        private readonly HashSet<(Guid Player, int Year)> _notices = [];

        public List<PlayerBirthdayV1> Published { get; } = [];

        public int RangeCalls { get; private set; }

        public async Task<IReadOnlyList<(DateOnly Date, BirthdayCandidate Candidate)>> Between(TenantId tenantId, DateOnly from, int days, int max, CancellationToken ct)
        {
            RangeCalls++;
            var result = new List<(DateOnly, BirthdayCandidate)>();
            for (var i = 0; i < days; i++)
            {
                var date = from.AddDays(i);
                result.AddRange((await On(tenantId, date, ct)).Select(c => (date, c)));
            }

            return result.Take(max).ToList();
        }

        public Task<IReadOnlyList<BirthdayCandidate>> On(TenantId tenantId, DateOnly date, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<BirthdayCandidate>>(players.Items
                .Where(p => p.TenantId == tenantId && BirthdayRule.Matches(p.Details.BirthDate, date))
                .Select(p => new BirthdayCandidate(p.Id.Value, p.Number.Value, p.Details.FirstName, p.Details.LastName, p.HostId?.Value, _notices.Contains((p.Id.Value, date.Year))))
                .ToList());

        public Task Publish(TenantId tenantId, int year, IReadOnlyList<PlayerBirthdayV1> events, CancellationToken ct)
        {
            foreach (var e in events)
            {
                if (!_notices.Add((e.PlayerId, year)))
                {
                    throw new InvalidOperationException("Aynı yıl için ikinci bildirim yazılamaz.");
                }

                Published.Add(e);
            }

            return Task.CompletedTask;
        }
    }
}
