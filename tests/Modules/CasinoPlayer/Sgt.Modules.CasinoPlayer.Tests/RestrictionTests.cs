using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Cards;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Application.Restrictions;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Tests;

/// <summary>Spec 024: kendini dışlama, casino yasağı, kara liste.</summary>
public sealed class RestrictionTests
{
    private static readonly UserId Officer = new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"));
    private static readonly UserId Manager = new(Guid.Parse("00000000-0000-0000-0000-0000000000c2"));
    private readonly FakePlayers _players = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new();

    [Theory]
    [InlineData(RestrictionType.Banned, true, false)]
    [InlineData(RestrictionType.SelfExcluded, true, false)]
    [InlineData(RestrictionType.Blacklisted, false, true)]
    public async Task KK1_KK3_blocking_types_restrict_and_blacklist_only_warns(RestrictionType type, bool restricted, bool warning)
    {
        var id = await Register("K1");
        await Add(id, type);

        var status = await new PlayerStatusQuery(_players, _clock).GetStatus(PlayerTests.Tenant, id.Value, default);

        Assert.Equal(restricted, status!.IsRestricted);
        Assert.Equal(warning, status.HasWarning);
        Assert.Equal([type.ToString()], status.ActiveRestrictions);
    }

    [Fact]
    public async Task Statuses_of_many_players_are_read_in_one_light_query_and_missing_players_are_omitted()
    {
        var a = await Register("K9");
        var b = await Register("K10");
        await Add(b, RestrictionType.Banned);
        var before = _players.GetLightCalls;

        var query = new PlayerStatusQuery(_players, _clock);
        var statuses = await query.GetStatuses(PlayerTests.Tenant, [a.Value, b.Value, Guid.NewGuid(), a.Value], default);

        Assert.Equal(before + 1, _players.GetLightCalls);
        Assert.Equal(2, statuses.Count);
        Assert.False(statuses[a.Value].IsRestricted);
        Assert.True(statuses[b.Value].IsRestricted);
        Assert.Empty(await query.GetStatuses(PlayerTests.Tenant, [], default));
    }

    [Fact]
    public async Task KK3_status_without_restrictions_is_clean()
    {
        var id = await Register("K2");

        var status = await new PlayerStatusQuery(_players, _clock).GetStatus(PlayerTests.Tenant, id.Value, default);

        Assert.False(status!.IsRestricted);
        Assert.False(status.HasWarning);
        Assert.Empty(status.ActiveRestrictions!);
    }

    [Fact]
    public async Task KK2_same_active_type_cannot_be_added_twice_but_other_types_can()
    {
        var id = await Register("K3");
        await Add(id, RestrictionType.Banned);

        Assert.Equal(PlayerErrors.RestrictionAlreadyActive, (await Add(id, RestrictionType.Banned)).Error);
        Assert.True((await Add(id, RestrictionType.Blacklisted)).IsSuccess);
    }

    [Fact]
    public async Task KK2_type_can_be_added_again_after_removal_or_expiry()
    {
        var id = await Register("K4");
        var first = await Add(id, RestrictionType.Banned, Officer);
        await Remove(id, first.Value, Manager);
        var second = await Add(id, RestrictionType.Banned, Officer, until: PlayerTests.Now.AddDays(1));
        _clock.UtcNow = PlayerTests.Now.AddDays(2); // süre doldu

        Assert.True(second.IsSuccess);
        Assert.True((await Add(id, RestrictionType.Banned, Officer)).IsSuccess);
    }

    [Fact]
    public async Task KK4_blocking_restriction_prevents_card_issue_but_blacklist_does_not()
    {
        var banned = await Register("K5");
        var listed = await Register("K6");
        await Add(banned, RestrictionType.SelfExcluded);
        await Add(listed, RestrictionType.Blacklisted);
        var issue = new IssuePlayerCardHandler(_players, _unitOfWork, _clock);

        var denied = await issue.Handle(new IssuePlayerCardCommand(PlayerTests.Tenant, banned, "888001", PlayerTests.Audit()), default);
        var allowed = await issue.Handle(new IssuePlayerCardCommand(PlayerTests.Tenant, listed, "888002", PlayerTests.Audit()), default);

        Assert.Equal(PlayerErrors.PlayerRestricted, denied.Error);
        Assert.True(allowed.IsSuccess);
        Assert.Null((await _players.Get(PlayerTests.Tenant, banned, default))!.ActiveCard);
    }

    [Fact]
    public async Task KK5_adder_cannot_remove_but_another_user_can_and_removal_is_marked()
    {
        var id = await Register("K7");
        var restriction = await Add(id, RestrictionType.Banned, Officer);

        Assert.Equal(PlayerErrors.FourEyesRequired, (await Remove(id, restriction.Value, Officer)).Error);
        Assert.True((await Remove(id, restriction.Value, Manager)).IsSuccess);

        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        var removed = Assert.Single(player.Restrictions);
        Assert.Equal(Manager, removed.RemovedBy);
        Assert.False(player.IsRestricted(PlayerTests.Now));
        Assert.Equal(PlayerErrors.RestrictionNotFound, (await Remove(id, restriction.Value, Manager)).Error);
    }

    [Fact]
    public async Task KK5_blacklist_removal_is_also_four_eyes()
    {
        var id = await Register("K8");
        var restriction = await Add(id, RestrictionType.Blacklisted, Officer);

        Assert.Equal(PlayerErrors.FourEyesRequired, (await Remove(id, restriction.Value, Officer)).Error);
    }

    [Fact]
    public async Task KK7_player_history_includes_removed_and_tenant_list_filters_by_type()
    {
        var a = await Register("K9");
        var b = await Register("K10");
        var removed = await Add(a, RestrictionType.Banned, Officer);
        await Remove(a, removed.Value, Manager);
        await Add(a, RestrictionType.Blacklisted);
        await Add(b, RestrictionType.Banned);

        var history = await new ListPlayerRestrictionsHandler(_players, _clock).Handle(new ListPlayerRestrictionsQuery(PlayerTests.Tenant, a), default);
        var banned = await new ListActiveRestrictionsHandler(_players).Handle(new ListActiveRestrictionsQuery(PlayerTests.Tenant, RestrictionType.Banned), default);
        var all = await new ListActiveRestrictionsHandler(_players).Handle(new ListActiveRestrictionsQuery(PlayerTests.Tenant, null), default);

        Assert.Equal(2, history.Value.Count);
        Assert.Single(history.Value, h => h.IsActive);
        Assert.Equal("P000002", Assert.Single(banned).PlayerNumber);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task KK8_view_marks_warning_and_blocking_restrictions()
    {
        var id = await Register("K11");
        await Add(id, RestrictionType.Blacklisted);

        var view = await new GetPlayerHandler(_players, _clock).Handle(new GetPlayerQuery(PlayerTests.Tenant, id), default);

        Assert.False(view!.IsRestricted);
        Assert.True(view.HasWarning);
        Assert.False(Assert.Single(view.ActiveRestrictions).Blocks);
    }

    [Fact]
    public async Task KK9_add_and_remove_record_type_only()
    {
        var id = await Register("K12");
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        var restriction = await Add(id, RestrictionType.SelfExcluded, Officer, note: "Ahmet talep etti");
        await Remove(id, restriction.Value, Manager);

        Assert.Equal([PlayerChangeKind.RestrictionAdded, PlayerChangeKind.RestrictionRemoved], player.PendingChanges.Select(c => c.Kind));
        Assert.All(player.PendingChanges, c => Assert.Equal("SelfExcluded", c.Detail));
    }

    private Task<Result<Guid>> Add(PlayerId id, RestrictionType type, UserId? by = null, DateTimeOffset? until = null, string? note = null) =>
        new AddPlayerRestrictionHandler(_players, _unitOfWork, _clock).Handle(
            new AddPlayerRestrictionCommand(PlayerTests.Tenant, id, type, note, until, PlayerTests.Audit(by)), default);

    private Task<Result> Remove(PlayerId id, Guid restrictionId, UserId by) =>
        new RemovePlayerRestrictionHandler(_players, _unitOfWork, _clock).Handle(
            new RemovePlayerRestrictionCommand(PlayerTests.Tenant, id, restrictionId, PlayerTests.Audit(by)), default);

    private async Task<PlayerId> Register(string document) =>
        new((await new RegisterPlayerHandler(_players, _unitOfWork, _clock).Handle(
            new RegisterPlayerCommand(PlayerTests.Tenant, PlayerTests.Details(document: document), PlayerTests.Audit()), default)).Value.PlayerId);
}
