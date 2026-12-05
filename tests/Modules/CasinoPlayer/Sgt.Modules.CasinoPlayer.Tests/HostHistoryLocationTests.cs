using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.History;
using Sgt.Modules.CasinoPlayer.Application.Hosts;
using Sgt.Modules.CasinoPlayer.Application.Location;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Application.Profile;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Tests;

/// <summary>Spec 020: geçmiş, host atama, konum.</summary>
public sealed class HostHistoryLocationTests
{
    private static readonly UserId Host = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    private readonly FakePlayers _players = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new();

    [Fact]
    public async Task KK3_host_is_assigned_unassigned_and_repeat_is_rejected()
    {
        var id = await Register("H1");
        var handler = new AssignPlayerHostHandler(_players, _unitOfWork, _clock);

        Assert.True((await handler.Handle(new AssignPlayerHostCommand(PlayerTests.Tenant, id, Host, PlayerTests.Audit()), default)).IsSuccess);
        Assert.Equal(PlayerErrors.HostUnchanged, (await handler.Handle(new AssignPlayerHostCommand(PlayerTests.Tenant, id, Host, PlayerTests.Audit()), default)).Error);
        Assert.True((await handler.Handle(new AssignPlayerHostCommand(PlayerTests.Tenant, id, null, PlayerTests.Audit()), default)).IsSuccess);
        Assert.Null((await _players.Get(PlayerTests.Tenant, id, default))!.HostId);
    }

    [Fact]
    public async Task KK3_assignment_records_change_without_personal_data()
    {
        var id = await Register("H2");
        var player = (await _players.Get(PlayerTests.Tenant, id, default))!;
        player.ClearPendingChanges();

        player.AssignHost(Host, PlayerTests.Audit(), PlayerTests.Now);

        var change = Assert.Single(player.PendingChanges);
        Assert.Equal(PlayerChangeKind.HostAssigned, change.Kind);
        Assert.Equal(string.Empty, change.Detail);
    }

    [Fact]
    public async Task KK4_host_portfolio_lists_only_that_hosts_players()
    {
        var mine = await Register("H3");
        await Register("H4");
        await new AssignPlayerHostHandler(_players, _unitOfWork, _clock).Handle(new AssignPlayerHostCommand(PlayerTests.Tenant, mine, Host, PlayerTests.Audit()), default);

        var list = await new ListHostPlayersHandler(_players).Handle(new ListHostPlayersQuery(PlayerTests.Tenant, Host), default);
        var viaContract = await new HostPortfolioQuery(_players).PlayersOf(PlayerTests.Tenant, Host.Value, default);

        Assert.Equal(mine.Value, Assert.Single(list).PlayerId);
        Assert.Equal(mine.Value, Assert.Single(viaContract).PlayerId);
    }

    [Fact]
    public async Task KK3_player_host_is_read_with_name_empty_without_host_and_not_found_for_unknown_player()
    {
        var id = await Register("H5");
        var handler = new GetPlayerHostHandler(_players, new FakeUserNames().Add(Host, "Mehmet Host"));

        var none = (await handler.Handle(new GetPlayerHostQuery(PlayerTests.Tenant, id), default)).Value;
        await new AssignPlayerHostHandler(_players, _unitOfWork, _clock).Handle(new AssignPlayerHostCommand(PlayerTests.Tenant, id, Host, PlayerTests.Audit()), default);
        var assigned = (await handler.Handle(new GetPlayerHostQuery(PlayerTests.Tenant, id), default)).Value;
        var unknown = await handler.Handle(new GetPlayerHostQuery(PlayerTests.Tenant, new PlayerId(Guid.NewGuid())), default);

        Assert.Equal((id.Value, (Guid?)null, (string?)null), (none.PlayerId, none.HostUserId, none.HostName));
        Assert.Equal((Host.Value, "Mehmet Host"), (assigned.HostUserId, assigned.HostName));
        Assert.Equal(PlayerErrors.PlayerNotFound, unknown.Error);
    }

    [Fact]
    public async Task KK2_history_range_is_required_ordered_and_bounded()
    {
        var id = await Register("H5");
        var reader = new FakeHistory();
        var handler = new GetPlayerHistoryHandler(_players, reader);

        var ok = await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)), default);
        var tooLong = await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, new DateOnly(2026, 10, 1), new DateOnly(2027, 1, 1)), default);
        var reversed = await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 4)), default);
        var missing = await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, PlayerId.New(), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 2)), default);

        Assert.True(ok.IsSuccess); // tam 92 gün
        Assert.Equal(GetPlayerHistoryHandler.InvalidRange, tooLong.Error);
        Assert.Equal(GetPlayerHistoryHandler.InvalidRange, reversed.Error);
        Assert.Equal(PlayerErrors.PlayerNotFound, missing.Error);
        Assert.Equal(GetPlayerHistoryHandler.DefaultLimit + 1, reader.LastTake);
    }

    [Fact]
    public async Task KK2_history_pages_with_cursor_instead_of_silent_truncation()
    {
        var id = await Register("H8");
        var at = PlayerTests.Now;
        var entries = Enumerable.Range(0, 5).Select(i => new PlayerHistoryEntry(Guid.NewGuid(), "Registered", "x", Guid.NewGuid(), "T", "R", at.AddMinutes(-i))).ToList();
        var reader = new FakeHistory { Rows = entries };
        var handler = new GetPlayerHistoryHandler(_players, reader);
        var day = DateOnly.FromDateTime(at.UtcDateTime);

        var first = (await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, day, day, Limit: 2), default)).Value;
        var second = (await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, day, day, first.NextCursor, 2), default)).Value;
        var last = (await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, day, day, second.NextCursor, 2), default)).Value;
        var bad = await handler.Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, day, day, "bozuk", 2), default);

        Assert.Equal(2, first.Items.Count);
        Assert.NotNull(first.NextCursor);
        Assert.Equal(entries.Skip(2).Take(2).Select(e => e.Id), second.Items.Select(e => e.Id));
        Assert.Single(last.Items);
        Assert.Null(last.NextCursor);
        Assert.Equal(GetPlayerHistoryHandler.InvalidCursor, bad.Error);
    }

    [Fact]
    public async Task KK2_history_range_is_converted_from_business_days_to_utc()
    {
        var id = await Register("H6");
        var reader = new FakeHistory();

        await new GetPlayerHistoryHandler(_players, reader).Handle(new GetPlayerHistoryQuery(PlayerTests.Tenant, id, new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 26)), default);

        // Asia/Famagusta 26.10.2026: UTC+3 (yaz saati bitişi 25.10 03:00 → UTC+2'ye geçer)
        Assert.Equal(TimeSpan.FromHours(24), reader.LastTo - reader.LastFrom);
        Assert.Equal(TimeSpan.Zero, reader.LastFrom.Offset);
    }

    [Fact]
    public async Task KK5_locator_collects_sources_and_unknown_player_is_not_found()
    {
        var id = await Register("H7");
        var table = new FakeSource(new PlayerLocationView(LocationKind.Table, "BJ-1", PlayerTests.Now.AddMinutes(-30)));
        var slot = new FakeSource(new PlayerLocationView(LocationKind.Slot, "A-102", PlayerTests.Now.AddMinutes(-5)));
        var none = new FakeSource(null);
        var handler = new LocatePlayerHandler(_players, [table, none, slot]);

        var found = await handler.Handle(new LocatePlayerQuery(PlayerTests.Tenant, id), default);
        var empty = await new LocatePlayerHandler(_players, [none]).Handle(new LocatePlayerQuery(PlayerTests.Tenant, id), default);
        var missing = await handler.Handle(new LocatePlayerQuery(PlayerTests.Tenant, PlayerId.New()), default);

        Assert.Equal(["A-102", "BJ-1"], found.Value.Select(l => l.Place));
        Assert.Empty(empty.Value);
        Assert.Equal(PlayerErrors.PlayerNotFound, missing.Error);
    }

    private async Task<PlayerId> Register(string document)
    {
        var result = await new RegisterPlayerHandler(_players, _unitOfWork, _clock).Handle(
            new RegisterPlayerCommand(PlayerTests.Tenant, PlayerTests.Details(document: document), PlayerTests.Audit()), default);
        return new PlayerId(result.Value.PlayerId);
    }

    private sealed class FakeHistory : IPlayerHistoryReader
    {
        public int LastTake { get; private set; }

        public List<PlayerHistoryEntry> Rows { get; init; } = [];

        public DateTimeOffset LastFrom { get; private set; }

        public DateTimeOffset LastTo { get; private set; }

        public Task<IReadOnlyList<PlayerHistoryEntry>> Page(TenantId tenantId, PlayerId playerId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
        {
            (LastFrom, LastTo, LastTake) = (from, to, take);
            var rows = Rows.AsEnumerable();
            if (beforeId is { } id)
            {
                rows = rows.SkipWhile(r => r.Id != id).Skip(1);
            }

            return Task.FromResult<IReadOnlyList<PlayerHistoryEntry>>(rows.Take(take).ToList());
        }
    }

    private sealed class FakeSource(PlayerLocationView? location) : IPlayerLocationSource
    {
        public Task<PlayerLocationView?> CurrentLocation(TenantId tenantId, PlayerId playerId, CancellationToken ct) => Task.FromResult(location);
    }
}
