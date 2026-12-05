using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.GamingFloor.Application.Hands;
using Sgt.Modules.GamingFloor.Application.Devices;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Application.Ratings;
using Sgt.Modules.GamingFloor.Application.Rfid;
using Sgt.Modules.GamingFloor.Application.Tables;
using Sgt.Modules.GamingFloor.Application.Terminals;
using Sgt.Modules.GamingFloor.Domain;
using Sgt.Modules.GamingFloor.Infrastructure.Devices;

namespace Sgt.Modules.GamingFloor.Tests;

/// <summary>Spec 027 (inspector el sonu), 028 (canlı chip takibi), 029 (RFID).</summary>
public sealed class InspectorTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));
    private static readonly Guid Player = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    private readonly FloorFakes.Tables _tables = new();
    private readonly FloorFakes.Ratings _ratings = new();
    private readonly FloorFakes.Terminals _terminals = new();
    private readonly FloorFakes.Events _events = new();
    private readonly Dictionary<string, string> _keys = [];
    private DeviceGate Gate => new(_terminals, _events, _unitOfWork, _clock, _tracker);
    private readonly DeviceFailureTracker _tracker = new(new DeviceLockoutOptions(3, TimeSpan.FromMinutes(10)));
    private readonly FloorFakes.Players _players = new();
    private readonly FloorFakes.UnitOfWork _unitOfWork = new();
    private readonly FloorFakes.ManualClock _clock = new() { UtcNow = T0 };

    private static readonly UserId Inspector = UserId.New();
    private static readonly UserId Attacker = UserId.New();

    private static AuditContext Audit(string terminal = "TAB-01", UserId? actor = null) => new(actor ?? Inspector, terminal, ReasonCode.Of("HAND"), Guid.NewGuid());

    [Theory]
    [InlineData("IP:10.0.0.5")]
    [InlineData("x")]
    public async Task KK1_terminal_codes_must_be_real_names(string code)
    {
        var result = await new RegisterTerminalHandler(_terminals, _unitOfWork, _clock).Handle(
            new RegisterTerminalCommand(Tenant, code, TerminalKind.Tablet, Audit()), default);

        Assert.Equal(FloorErrors.InvalidTerminalCode, result.Error);
    }

    [Fact]
    public async Task KK1_terminal_registers_once_and_revokes()
    {
        var id = (await Register("tab-01")).Value;
        Assert.Equal(FloorErrors.TerminalAlreadyRegistered, (await Register("TAB-01")).Error);
        Assert.NotNull(await _terminals.FindActive(Tenant, "TAB-01", default));

        Assert.True((await new RevokeTerminalHandler(_terminals, _unitOfWork, _clock).Handle(new RevokeTerminalCommand(Tenant, id, Audit()), default)).IsSuccess);

        Assert.Null(await _terminals.FindActive(Tenant, "TAB-01", default));
        Assert.Equal(FloorErrors.TerminalAlreadyRevoked,
            (await new RevokeTerminalHandler(_terminals, _unitOfWork, _clock).Handle(new RevokeTerminalCommand(Tenant, id, Audit()), default)).Error);
    }

    [Fact]
    public async Task KK2_personal_or_revoked_device_cannot_record()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");

        Assert.Equal(FloorErrors.DeviceNotRegistered, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "MY-PHONE")).Error);
        Assert.Equal(FloorErrors.DeviceNotRegistered, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "IP:10.1.1.1")).Error);
        Assert.True((await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "tab-01")).IsSuccess);
    }

    [Fact]
    public async Task KK2_spoofed_terminal_name_without_or_with_wrong_key_is_rejected_and_audited()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");

        var missing = await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "TAB-01", key: "");
        var wrong = await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "TAB-01", key: "not-the-secret");
        var good = await Hand(ratingId, Guid.NewGuid(), 100m, 50m);

        Assert.Equal(FloorErrors.DeviceNotRegistered, missing.Error);
        Assert.Equal(FloorErrors.DeviceNotRegistered, wrong.Error);
        Assert.True(good.IsSuccess);
        Assert.Equal(2, _events.Items.Count(c => c.Kind == FloorChangeKind.DeviceRejected));
        Assert.DoesNotContain(_events.Items, c => c.Detail.Contains("not-the-secret", StringComparison.Ordinal) || c.Detail.Contains(KeyOf("TAB-01")!, StringComparison.Ordinal));
    }

    [Fact]
    public async Task KK2_key_is_stored_only_as_hash_and_rotation_invalidates_the_old_key()
    {
        var id = (await Register("TAB-01")).Value;
        var oldKey = KeyOf("TAB-01")!;
        var terminal = _terminals.Items.Single();
        Assert.DoesNotContain(oldKey, terminal.KeyHash, StringComparison.Ordinal);
        Assert.True(terminal.AcceptsKey(oldKey));

        var rotated = await new RotateTerminalKeyHandler(_terminals, _unitOfWork, _clock).Handle(new RotateTerminalKeyCommand(Tenant, id, Audit()), default);

        Assert.True(rotated.IsSuccess);
        Assert.NotEqual(oldKey, rotated.Value.DeviceKey);
        Assert.False(terminal.AcceptsKey(oldKey));
        Assert.True(terminal.AcceptsKey(rotated.Value.DeviceKey));
        Assert.Contains(terminal.PendingChanges, c => c.Kind == FloorChangeKind.TerminalKeyRotated);
    }

    [Fact]
    public async Task KK3_hand_updates_chips_and_cannot_go_negative_or_outside_limits()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");

        var win = await Hand(ratingId, Guid.NewGuid(), 200m, 300m);
        var loss = await Hand(ratingId, Guid.NewGuid(), 100m, -150m);

        Assert.Equal(1_300m, win.Value.ChipsInFront);
        Assert.Equal(1_150m, loss.Value.ChipsInFront);
        Assert.Equal(300m, loss.Value.TotalBet);
        Assert.Equal(2, loss.Value.HandCount);
        Assert.Equal(FloorErrors.InsufficientChips, (await Hand(ratingId, Guid.NewGuid(), 100m, -5_000m)).Error);
        Assert.Equal(FloorErrors.BetOutsideLimits, (await Hand(ratingId, Guid.NewGuid(), 6_000m, 10m)).Error);
        Assert.Equal(FloorErrors.InvalidResult, (await Hand(ratingId, Guid.NewGuid(), 100m, 1.234m)).Error);
        Assert.Equal(1_150m, _ratings.Items.Single().ChipsInFront);
    }

    [Fact]
    public async Task KK4_chip_adjustment_does_not_count_as_a_hand()
    {
        var (_, ratingId) = await Seated(opening: 500m);
        await Register("TAB-01");
        await Hand(ratingId, Guid.NewGuid(), 100m, 100m);

        var adjust = await new RecordChipAdjustmentHandler(Gate, _tables, _ratings, _unitOfWork, _clock)
            .Handle(new RecordChipAdjustmentCommand(Tenant, ratingId, Guid.NewGuid(), 400m, Audit(), KeyOf("TAB-01")), default);

        Assert.Equal(1_000m, adjust.Value.ChipsInFront);
        Assert.Equal(1, adjust.Value.HandCount);
        Assert.Equal(100m, adjust.Value.TotalBet);
    }

    [Fact]
    public async Task KK5_same_request_returns_stored_result_and_different_content_conflicts()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");
        var requestId = Guid.NewGuid();

        var first = await Hand(ratingId, requestId, 200m, 300m);
        var again = await Hand(ratingId, requestId, 200m, 300m);
        var other = await Hand(ratingId, requestId, 200m, 400m);

        Assert.Equal(first.Value, again.Value);
        Assert.Equal(FloorErrors.DuplicateRequestMismatch, other.Error);
        Assert.Equal(1, _ratings.Items.Single().HandCount);
    }

    [Fact]
    public async Task KK6_finish_from_hands_computes_average_bet_result_and_theoretical_win()
    {
        var (_, ratingId) = await Seated(opening: 1_000m); // BJ: %2.5, 60 el/saat
        await Register("TAB-01");
        await Hand(ratingId, Guid.NewGuid(), 100m, 100m);
        await Hand(ratingId, Guid.NewGuid(), 200m, -50m);
        await Hand(ratingId, Guid.NewGuid(), 150m, -25m);
        _clock.UtcNow = T0.AddHours(2);

        var result = await new FinishRatingFromHandsHandler(Gate, _tables, _ratings, _unitOfWork, _clock)
            .Handle(new FinishRatingFromHandsCommand(Tenant, ratingId, Audit(), KeyOf("TAB-01")), default);

        Assert.True(result.IsSuccess);
        var rating = _ratings.Items.Single();
        Assert.Equal(150m, rating.AverageBet);
        Assert.Equal(25m, rating.PlayerResult);
        Assert.Equal(450m, rating.TheoreticalWin); // 150 × 60 × 2 × 0.025
        Assert.Contains(rating.PendingChanges, c => c.Kind == FloorChangeKind.RatingFinished);
    }

    [Fact]
    public async Task KK6_finish_from_hands_without_hands_fails()
    {
        var (_, ratingId) = await Seated(opening: 100m);
        await Register("TAB-01");

        var result = await new FinishRatingFromHandsHandler(Gate, _tables, _ratings, _unitOfWork, _clock)
            .Handle(new FinishRatingFromHandsCommand(Tenant, ratingId, Audit(), KeyOf("TAB-01")), default);

        Assert.Equal(FloorErrors.NoHandsRecorded, result.Error);
    }

    [Fact]
    public async Task Finish_from_hands_and_starting_with_opening_chips_need_a_registered_device_but_chipless_start_does_not()
    {
        var (tableId, ratingId) = await Seated(opening: 100m);
        await Register("TAB-01");
        await Hand(ratingId, Guid.NewGuid(), 100m, 100m);

        var unregistered = await new FinishRatingFromHandsHandler(Gate, _tables, _ratings, _unitOfWork, _clock)
            .Handle(new FinishRatingFromHandsCommand(Tenant, ratingId, Audit("PC-9")), default);
        var wrongKey = await new FinishRatingFromHandsHandler(Gate, _tables, _ratings, _unitOfWork, _clock)
            .Handle(new FinishRatingFromHandsCommand(Tenant, ratingId, Audit(), "wrong"), default);
        Assert.Equal(FloorErrors.DeviceNotRegistered, unregistered.Error);
        Assert.Equal(FloorErrors.DeviceNotRegistered, wrongKey.Error);
        Assert.True(_ratings.Items.First().IsRunning);

        var gated = new DeviceGatedStartRatingHandler(Gate, new StartRatingHandler(_tables, _ratings, _players, _unitOfWork, _clock));
        var chips = await gated.Handle(new StartRatingCommand(Tenant, tableId, Guid.NewGuid(), Audit("PC-9"), 5, 500m), default);
        var chipless = await gated.Handle(new StartRatingCommand(Tenant, tableId, Guid.NewGuid(), Audit("PC-9"), 6, 0m), default);
        var withKey = await gated.Handle(new StartRatingCommand(Tenant, tableId, Guid.NewGuid(), Audit(), 7, 500m, KeyOf("TAB-01")), default);
        Assert.Equal(FloorErrors.DeviceNotRegistered, chips.Error);
        Assert.True(chipless.IsSuccess);
        Assert.True(withKey.IsSuccess);
    }

    [Fact]
    public async Task KK7_seat_is_unique_among_running_ratings_and_validated()
    {
        var tableId = await OpenTable("BJ-20");
        Assert.True((await Start(tableId, Guid.NewGuid(), 3, 0m)).IsSuccess);

        Assert.Equal(FloorErrors.SeatTaken, (await Start(tableId, Guid.NewGuid(), 3, 0m)).Error);
        Assert.Equal(FloorErrors.InvalidSeat, (await Start(tableId, Guid.NewGuid(), 13, 0m)).Error);
        Assert.Equal(FloorErrors.InvalidChipAmount, (await Start(tableId, Guid.NewGuid(), 4, -1m)).Error);
    }

    [Fact]
    public async Task KK8_hand_publishes_event_data_from_the_record()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");
        var requestId = Guid.NewGuid();

        await Hand(ratingId, requestId, 200m, 300m);

        var entry = Assert.Single(_ratings.Items.Single().PendingEntries);
        Assert.Equal(requestId, entry.RequestId);
        Assert.Equal(ChipEntryKind.Hand, entry.Kind);
        Assert.Equal(1_300m, entry.ChipsAfter);
        Assert.Equal("TAB-01", entry.Audit.Terminal);
    }

    [Fact]
    public async Task Spec028_live_view_shows_chips_wagered_and_opening_stock()
    {
        var tableId = await OpenTable("BJ-21", openingStock: 50_000m);
        var ratingId = (await Start(tableId, Player, 2, 1_000m)).Value;
        await Register("TAB-01");
        await Hand(ratingId, Guid.NewGuid(), 200m, 300m);
        await Hand(ratingId, Guid.NewGuid(), 100m, -50m);

        var view = (await new GetTableChipsHandler(_tables, _ratings, _players).Handle(new GetTableChipsQuery(Tenant, tableId), default))!;

        Assert.Equal(50_000m, view.OpeningStock);
        Assert.Equal(-250m, view.HouseResult);
        var seat = Assert.Single(view.Players);
        Assert.Equal(2, seat.Seat);
        Assert.Equal("P000001", seat.PlayerNumber);
        Assert.Equal(1_250m, seat.ChipsInFront);
        Assert.Equal(300m, seat.TotalWagered);
        Assert.Equal(2, seat.HandCount);
    }

    [Fact]
    public async Task Live_view_and_running_list_read_player_statuses_in_one_batch_not_per_seat()
    {
        var tableId = await OpenTable("BJ-23");
        foreach (var seat in new[] { 1, 2, 3, 4, 5 })
        {
            await Start(tableId, Guid.NewGuid(), seat, 100m);
        }

        var view = (await new GetTableChipsHandler(_tables, _ratings, _players).Handle(new GetTableChipsQuery(Tenant, tableId), default))!;
        var running = await new ListRunningRatingsHandler(_ratings, _players).Handle(new ListRunningRatingsQuery(Tenant, tableId), default);

        Assert.Equal(5, view.Players.Count);
        Assert.All(view.Players, p => Assert.Equal("P000001", p.PlayerNumber));
        Assert.Equal(5, running.Count);
        Assert.Equal(2, _players.BatchCalls);
        Assert.Equal(0, _players.SingleCalls - 5); // yalnız Start içindeki 5 tek okuma
    }

    [Fact]
    public async Task Spec028_opening_stock_must_be_non_negative_with_two_decimals()
    {
        var tableId = (await new DefineTableHandler(_tables, _unitOfWork, _clock).Handle(
            new DefineTableCommand(Tenant, "BJ-22", GameType.Blackjack, "TRY", 50m, 5_000m, 2.5m, 60, Audit()), default)).Value;

        var negative = await new OpenTableSessionHandler(_tables, _unitOfWork, _clock).Handle(new TableSessionCommand(Tenant, tableId, Audit(), -1m), default);
        var decimals = await new OpenTableSessionHandler(_tables, _unitOfWork, _clock).Handle(new TableSessionCommand(Tenant, tableId, Audit(), 1.234m), default);

        Assert.Equal(FloorErrors.InvalidOpeningStock, negative.Error);
        Assert.Equal(FloorErrors.InvalidOpeningStock, decimals.Error);
    }

    [Fact]
    public async Task Spec029_card_scan_seats_the_player()
    {
        var tableId = await OpenTable("BJ-30");
        await Register("TAB-01");
        var device = new SimulatedRfidDevice();
        device.QueueCard("TAB-01", "04A1B2C3");
        _players.Cards["04A1B2C3"] = Player;

        var result = await SeatByCard(tableId, device, 5, 500m);

        Assert.True(result.IsSuccess);
        Assert.Equal(Player, _ratings.Items.Single().PlayerId);
        Assert.Equal(5, _ratings.Items.Single().Seat);
        Assert.Equal(500m, _ratings.Items.Single().ChipsInFront);
    }

    [Fact]
    public async Task Spec029_unknown_card_unconfigured_reader_and_personal_device_are_rejected()
    {
        var tableId = await OpenTable("BJ-31");
        await Register("TAB-01");
        var device = new SimulatedRfidDevice();
        device.QueueCard("TAB-01", "DEADBEEF");

        Assert.Equal(FloorErrors.CardNotRecognized, (await SeatByCard(tableId, device, 1, 0m)).Error);
        Assert.Equal(FloorErrors.RfidNotConfigured, (await SeatByCard(tableId, new UnconfiguredRfidDevice(), 1, 0m)).Error);
        Assert.Equal(FloorErrors.DeviceNotRegistered, (await SeatByCard(tableId, device, 1, 0m, "PHONE")).Error);
        Assert.Empty(_ratings.Items);
    }

    [Fact]
    public async Task Lockout_after_n_failures_locks_terminal_even_for_correct_key_audits_once_and_expires()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");

        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(FloorErrors.DeviceNotRegistered, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad")).Error);
        }

        Assert.DoesNotContain(_events.Items, c => c.Kind == FloorChangeKind.DeviceLocked);
        Assert.Equal(FloorErrors.DeviceNotRegistered, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad")).Error);
        Assert.Single(_events.Items, c => c.Kind == FloorChangeKind.DeviceLocked);

        // Kilitli kullanıcı yanlış sırla DeviceLocked alır; doğru sır her zaman geçer.
        Assert.Equal(FloorErrors.DeviceLocked, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad")).Error);
        Assert.Single(_events.Items, c => c.Kind == FloorChangeKind.DeviceLocked);
        Assert.Equal(3, _events.Items.Count(c => c.Kind == FloorChangeKind.DeviceRejected));
        Assert.True((await Hand(ratingId, Guid.NewGuid(), 100m, 50m)).IsSuccess);
    }

    [Fact]
    public async Task Lockout_is_per_user_other_users_wrong_attempts_never_block_the_real_device()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");

        for (var i = 0; i < 5; i++)
        {
            await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad", actor: Attacker);
        }

        Assert.Single(_events.Items, c => c.Kind == FloorChangeKind.DeviceLocked);
        Assert.Equal(FloorErrors.DeviceLocked, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad", actor: Attacker)).Error);
        Assert.Equal(FloorErrors.DeviceNotRegistered, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad2", actor: Inspector)).Error);
        Assert.True((await Hand(ratingId, Guid.NewGuid(), 100m, 50m)).IsSuccess);
    }

    [Fact]
    public async Task Lockout_is_per_terminal_success_resets_counter_and_unknown_names_are_not_tracked()
    {
        var (_, ratingId) = await Seated(opening: 1_000m);
        await Register("TAB-01");
        await Register("TAB-02");

        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad");
        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad");
        Assert.True((await Hand(ratingId, Guid.NewGuid(), 100m, 50m)).IsSuccess); // sayaç sıfırlanır
        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad");
        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, key: "bad");
        Assert.True((await Hand(ratingId, Guid.NewGuid(), 100m, 50m)).IsSuccess);

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(FloorErrors.DeviceNotRegistered, (await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "GHOST", key: "x")).Error);
        }

        Assert.DoesNotContain(_events.Items, c => c.Kind == FloorChangeKind.DeviceLocked);
        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "TAB-02", key: "bad");
        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "TAB-02", key: "bad");
        await Hand(ratingId, Guid.NewGuid(), 100m, 50m, "TAB-02", key: "bad");
        Assert.True((await Hand(ratingId, Guid.NewGuid(), 100m, 50m)).IsSuccess); // TAB-01 etkilenmez
    }

    [Fact]
    public void Lockout_options_fall_back_to_safe_defaults()
    {
        var o = new DeviceLockoutOptions(0, TimeSpan.Zero);

        Assert.Equal(5, o.MaxFailures);
        Assert.Equal(TimeSpan.FromMinutes(15), o.LockDuration);
    }

    [Fact]
    public async Task Card_resolver_adapter_maps_contract_and_hides_restricted_or_unknown_cards()
    {
        var cards = new FakeCardQuery();
        cards.Add("04A1B2C3", new PlayerCardMatchDto(Player, "P000001", false));
        cards.Add("BANNED01", new PlayerCardMatchDto(Guid.NewGuid(), "P000002", true));
        var resolver = new PlayerCardResolver(cards);

        Assert.Equal(Player, await resolver.FindPlayerByCard(Tenant, "04A1B2C3", default));
        Assert.Null(await resolver.FindPlayerByCard(Tenant, "BANNED01", default));
        Assert.Null(await resolver.FindPlayerByCard(Tenant, "UNKNOWN1", default));
    }

    [Fact]
    public async Task Spec029_writer_port_records_card_data_on_simulated_device()
    {
        var device = new SimulatedRfidDevice();

        var result = await ((IRfidWriter)device).Write("FRONT-1", new RfidCardData("P000001", "04A1B2C3"), default);

        Assert.True(result.IsSuccess);
        Assert.Equal("04A1B2C3", Assert.Single(device.Written).Value.CardUid);
    }

    private async Task<Result<Guid>> Register(string code)
    {
        var result = await new RegisterTerminalHandler(_terminals, _unitOfWork, _clock).Handle(new RegisterTerminalCommand(Tenant, code, TerminalKind.Tablet, Audit()), default);
        if (result.IsFailure)
        {
            return result.Error;
        }

        _keys[CasinoTerminal.Normalize(code)] = result.Value.DeviceKey;
        return result.Value.TerminalId;
    }

    private string? KeyOf(string terminal) => _keys.GetValueOrDefault(CasinoTerminal.Normalize(terminal));

    private async Task<Guid> OpenTable(string code, decimal openingStock = 0m)
    {
        var tableId = (await new DefineTableHandler(_tables, _unitOfWork, _clock).Handle(
            new DefineTableCommand(Tenant, code, GameType.Blackjack, "TRY", 50m, 5_000m, 2.5m, 60, Audit()), default)).Value;
        await new OpenTableSessionHandler(_tables, _unitOfWork, _clock).Handle(new TableSessionCommand(Tenant, tableId, Audit(), openingStock), default);
        return tableId;
    }

    private Task<Result<Guid>> Start(Guid tableId, Guid player, int? seat, decimal opening) =>
        new StartRatingHandler(_tables, _ratings, _players, _unitOfWork, _clock).Handle(
            new StartRatingCommand(Tenant, tableId, player, Audit(), seat, opening), default);

    private async Task<(Guid TableId, Guid RatingId)> Seated(decimal opening)
    {
        var tableId = await OpenTable($"BJ-{Guid.NewGuid():N}"[..10]);
        return (tableId, (await Start(tableId, Player, 1, opening)).Value);
    }

    private Task<Result<HandRecordedView>> Hand(Guid ratingId, Guid requestId, decimal bet, decimal delta, string terminal = "TAB-01", string? key = null, UserId? actor = null) =>
        new RecordHandHandler(Gate, _tables, _ratings, _unitOfWork, _clock).Handle(
            new RecordHandCommand(Tenant, ratingId, requestId, bet, delta, Audit(terminal, actor), key ?? KeyOf(terminal)), default);

    private Task<Result<Guid>> SeatByCard(Guid tableId, IRfidReader reader, int seat, decimal opening, string terminal = "TAB-01") =>
        new SeatPlayerByCardHandler(Gate, reader, _players, new StartRatingHandler(_tables, _ratings, _players, _unitOfWork, _clock)).Handle(
            new SeatPlayerByCardCommand(Tenant, tableId, seat, opening, Audit(terminal), KeyOf(terminal)), default);
}
