using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Contracts;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Slot.Application.Counts;
using Sgt.Modules.Slot.Application.Handpays;
using Sgt.Modules.Slot.Application.Integration;
using Sgt.Modules.Slot.Application.Sessions;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;
using Sgt.Modules.Slot.Infrastructure.Integration;

namespace Sgt.Modules.Slot.Tests;

public sealed class HandpayTests
{
    private static readonly TenantId Tenant = SlotWorld.Tenant;
    private readonly SlotWorld _w = new();
    private readonly FakeHandpays _repo = new();
    private readonly FakeInbox _inbox = new();

    private RecordHandpayHandler Recorder => new(_repo, _w.Outbox, _w.Uow, _w.Clock);

    private DecideHandpayHandler Decider => new(_repo, _w.Outbox, _w.Uow, _w.Clock);

    private RecordHandpayCommand Cmd(Guid id, decimal amount = 1000.01m, decimal tax = 0, AuditContext? audit = null) =>
        new(Tenant, id, "ss-001", HandpayKind.Jackpot, amount, "TRY", tax, null, _w.Clock.UtcNow.AddMinutes(-1), "Jackpot 777", audit ?? SlotWorld.Audit());

    [Fact]
    public async Task Record_is_idempotent_by_id_and_a_changed_payload_is_a_mismatch()
    {
        var id = Guid.NewGuid();
        var audit = SlotWorld.Audit();
        Assert.True((await Recorder.Handle(Cmd(id, audit: audit), default)).IsSuccess);
        Assert.Equal(id, (await Recorder.Handle(Cmd(id, audit: audit), default)).Value);
        Assert.Single(_repo.Items);
        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await Recorder.Handle(Cmd(id, 5m), default)).Error);
        Assert.Equal("SS-001", _repo.Items[0].AssetNumber);
    }

    [Theory]
    [InlineData("0", "0.00", "1000.01")]
    [InlineData("20", "200.00", "800.01")]
    [InlineData("33.33", "333.30", "666.71")]
    public async Task Tax_withholding_is_optional_and_rounded_to_cents(string percent, string tax, string net)
    {
        var id = Guid.NewGuid();
        Assert.True((await Recorder.Handle(Cmd(id, 1000.01m, decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture)), default)).IsSuccess);
        var h = _repo.Items[0];
        Assert.Equal(decimal.Parse(tax, System.Globalization.CultureInfo.InvariantCulture), h.TaxAmount);
        Assert.Equal(decimal.Parse(net, System.Globalization.CultureInfo.InvariantCulture), h.Net.Amount);
    }

    [Theory]
    [InlineData("100")]
    [InlineData("-1")]
    [InlineData("10.123")]
    public async Task Invalid_tax_percent_is_rejected(string percent) =>
        Assert.Equal(SlotErrors.InvalidTaxPercent, (await Recorder.Handle(Cmd(Guid.NewGuid(), 100m, decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture)), default)).Error);

    [Fact]
    public async Task Requester_cannot_approve_and_approval_publishes_the_net_amount_for_the_cage()
    {
        var requester = SlotWorld.Audit();
        var id = Guid.NewGuid();
        await Recorder.Handle(Cmd(id, 1000m, 20, requester), default);

        var same = await Decider.Handle(new DecideHandpayCommand(Tenant, id, true, requester), default);
        Assert.Equal(FourEyesDecision.SameUser, same.Error);
        Assert.Empty(_w.Outbox.Events.OfType<HandpayApprovedV1>());

        Assert.True((await Decider.Handle(new DecideHandpayCommand(Tenant, id, true, SlotWorld.Audit()), default)).IsSuccess);
        var e = Assert.Single(_w.Outbox.Events.OfType<HandpayApprovedV1>());
        Assert.Equal((1000m, 200m, 800m), (e.GrossAmount, e.TaxAmount, e.NetAmount));
        Assert.Equal(HandpayStatus.Approved, _repo.Items[0].Status);
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await Decider.Handle(new DecideHandpayCommand(Tenant, id, false, SlotWorld.Audit()), default)).Error);
    }

    [Fact]
    public async Task Rejection_never_reaches_the_cage()
    {
        var id = Guid.NewGuid();
        await Recorder.Handle(Cmd(id), default);
        await Decider.Handle(new DecideHandpayCommand(Tenant, id, false, SlotWorld.Audit()), default);
        Assert.Empty(_w.Outbox.Events.OfType<HandpayApprovedV1>());
        Assert.Equal(HandpayStatus.Rejected, _repo.Items[0].Status);
    }

    [Fact]
    public async Task Paid_event_from_finance_marks_paid_once_and_unapproved_payment_is_refused()
    {
        var consumer = new HandpayPaidConsumer(_repo, _inbox, _w.Outbox, _w.Uow);
        var id = Guid.NewGuid();
        await Recorder.Handle(Cmd(id), default);
        StaffPayoutChangedV1 Applied(Guid eventId) => new(
            eventId, Guid.NewGuid(), _w.Clock.UtcNow, Tenant, SlotWorld.Audit(), Guid.NewGuid(), "Handpay", id, "Applied", "TRY", 1000.01m, "Cash", Guid.NewGuid(), null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => consumer.Handle(Applied(Guid.NewGuid()), default));

        await Decider.Handle(new DecideHandpayCommand(Tenant, id, true, SlotWorld.Audit()), default);
        var evt = Applied(Guid.NewGuid());
        await consumer.Handle(evt, default);
        await consumer.Handle(evt, default);
        Assert.Equal(HandpayStatus.Paid, _repo.Items[0].Status);
        Assert.Single(_w.Outbox.Events.OfType<SlotChangedV1>(), c => c.Kind == "HandpayPaid");
    }
}

public sealed class DropCountTests
{
    private static readonly TenantId Tenant = SlotWorld.Tenant;
    private readonly SlotWorld _w = new();
    private readonly FakeDrops _drops = new();

    private async Task<Guid> Count(decimal meterDrop, decimal counted, string note = "")
    {
        await _w.Record("SS-001", _w.Clock.UtcNow.AddSeconds(-1), SlotWorld.Meters(meterDrop * 10, 0, 0, 1, meterDrop), $"r-{Guid.NewGuid()}");
        var id = Guid.NewGuid();
        var result = await new RecordDropCountHandler(_w.Machines, _drops, _w.Alerts, _w.Outbox, _w.Uow, _w.Clock)
            .Handle(new RecordDropCountCommand(Tenant, id, "SS-001", counted, note, SlotWorld.Audit()), default);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : "");
        _w.Clock.UtcNow = _w.Clock.UtcNow.AddHours(1);
        return id;
    }

    [Fact]
    public async Task First_count_sets_the_baseline_and_later_counts_are_compared_to_the_meter_delta()
    {
        _w.AddMachine();
        await Count(1000m, 1000m);
        Assert.Null(_drops.Counts[0].Variance);

        await Count(1500m, 495m); // sayaç farkı 500, sayılan 495: fark -5, eşik 5 -> aşmaz
        Assert.Equal(-5m, _drops.Counts[1].Variance);
        Assert.False(_drops.Counts[1].OverThreshold);
        Assert.Empty(_w.Alerts.Items);

        await Count(2000m, 480m); // fark -20 > 5
        Assert.True(_drops.Counts[2].OverThreshold);
        Assert.Single(_w.Alerts.Items, a => a.Kind == AlertKind.DropVariance);
        Assert.Equal(-20m, _w.Outbox.Events.OfType<SlotDropCountedV1>().Last().Variance);
    }

    [Fact]
    public async Task Count_is_idempotent_and_requires_a_meter_reading()
    {
        _w.AddMachine();
        var handler = new RecordDropCountHandler(_w.Machines, _drops, _w.Alerts, _w.Outbox, _w.Uow, _w.Clock);
        var id = Guid.NewGuid();
        Assert.Equal(SlotErrors.NoMeterForCount, (await handler.Handle(new RecordDropCountCommand(Tenant, id, "SS-001", 10m, "", SlotWorld.Audit()), default)).Error);
        await _w.Record("SS-001", _w.Clock.UtcNow.AddSeconds(-1), SlotWorld.Meters(100m, 0, 0, 1, 100m), "m1");
        Assert.True((await handler.Handle(new RecordDropCountCommand(Tenant, id, "SS-001", 100m, "", SlotWorld.Audit()), default)).IsSuccess);
        Assert.Equal(id, (await handler.Handle(new RecordDropCountCommand(Tenant, id, "SS-001", 100m, "", SlotWorld.Audit()), default)).Value);
        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await handler.Handle(new RecordDropCountCommand(Tenant, id, "SS-001", 99m, "", SlotWorld.Audit()), default)).Error);
        Assert.Single(_drops.Counts);
        Assert.Equal(SlotErrors.InvalidDropCount, (await handler.Handle(new RecordDropCountCommand(Tenant, Guid.NewGuid(), "SS-001", -1m, "", SlotWorld.Audit()), default)).Error);
    }

    [Fact]
    public async Task Reversal_needs_a_second_person_is_single_use_and_removes_the_count_from_the_baseline()
    {
        _w.AddMachine();
        var first = await Count(1000m, 1000m);
        var second = await Count(1500m, 900m);
        var request = new RequestDropReversalHandler(_drops, _w.Outbox, _w.Uow, _w.Clock);
        var decide = new DecideDropReversalHandler(_drops, _w.Outbox, _w.Uow, _w.Clock);
        var requester = SlotWorld.Audit();
        var reversalId = Guid.NewGuid();

        Assert.True((await request.Handle(new RequestDropReversalCommand(Tenant, reversalId, second, "yanlış sayım", requester), default)).IsSuccess);
        Assert.Equal(SlotErrors.DropCountAlreadyReversed, (await request.Handle(new RequestDropReversalCommand(Tenant, Guid.NewGuid(), second, "tekrar", SlotWorld.Audit()), default)).Error);
        Assert.Equal(FourEyesDecision.SameUser, (await decide.Handle(new DecideDropReversalCommand(Tenant, reversalId, true, requester), default)).Error);
        Assert.Equal(1500m, await _drops.LatestValidMeterDrop(Tenant, _drops.Counts[0].MachineId, default)); // bekleyen istek tabanı değiştirmez

        Assert.True((await decide.Handle(new DecideDropReversalCommand(Tenant, reversalId, true, SlotWorld.Audit()), default)).IsSuccess);
        var reversed = _w.Outbox.Events.OfType<SlotDropCountedV1>().Last();
        Assert.Equal((-900m, second), (reversed.Counted, reversed.Reverses!.Value));
        Assert.Equal(1000m, await _drops.LatestValidMeterDrop(Tenant, _drops.Counts[0].MachineId, default));
        Assert.NotEqual(first, second);
    }
}

public sealed class SlotSessionTests
{
    private static readonly TenantId Tenant = SlotWorld.Tenant;
    private readonly SlotWorld _w = new();
    private readonly FakeSessions _sessions = new();
    private readonly FakePlayers _players = new();
    private readonly Guid _player = Guid.NewGuid();

    private CardInHandler CardIn => new(_w.Machines, _sessions, _players, _w.Outbox, _w.Uow, _w.Clock);

    private CardOutHandler CardOut => new(_w.Machines, _sessions, _w.Outbox, _w.Uow, _w.Clock);

    [Fact]
    public async Task Card_out_publishes_the_session_meter_delta_and_theoretical_win_once()
    {
        _w.AddMachine(theoreticalHold: 8m);
        _players.Restricted[_player] = false;
        await _w.Record("SS-001", _w.Clock.UtcNow.AddHours(-2), SlotWorld.Meters(1000m, 900m, 0, 100), "a");
        var id = Guid.NewGuid();
        Assert.True((await CardIn.Handle(new CardInCommand(Tenant, id, "SS-001", _player, SlotWorld.Audit()), default)).IsSuccess);

        await _w.Record("SS-001", _w.Clock.UtcNow.AddHours(-1), SlotWorld.Meters(1500.55m, 1300m, 50m, 160), "b");
        Assert.True((await CardOut.Handle(new CardOutCommand(Tenant, id, SlotWorld.Audit()), default)).IsSuccess);
        Assert.True((await CardOut.Handle(new CardOutCommand(Tenant, id, SlotWorld.Audit()), default)).IsSuccess);

        var e = Assert.Single(_w.Outbox.Events.OfType<SlotSessionEndedV1>());
        Assert.Equal((500.55m, 400m, 50m, 60L), (e.CoinIn, e.CoinOut, e.Jackpot, e.GamesPlayed));
        Assert.Equal(40.04m, e.TheoreticalWin); // 500.55 * %8 = 40.044 -> aşağı
        Assert.Equal(id, e.SessionId);
        Assert.Equal(_player, e.PlayerId);
    }

    [Fact]
    public async Task Restricted_unknown_and_double_sessions_are_refused()
    {
        _w.AddMachine();
        _w.AddMachine("SS-002");
        var restricted = Guid.NewGuid();
        _players.Restricted[restricted] = true;
        _players.Restricted[_player] = false;
        await _w.Record("SS-001", _w.Clock.UtcNow.AddHours(-1), SlotWorld.Meters(10m, 0, 0, 1), "a");
        await _w.Record("SS-002", _w.Clock.UtcNow.AddHours(-1), SlotWorld.Meters(10m, 0, 0, 1), "b");

        Assert.Equal(SlotErrors.PlayerRestricted, (await CardIn.Handle(new CardInCommand(Tenant, Guid.NewGuid(), "SS-001", restricted, SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.PlayerNotFound, (await CardIn.Handle(new CardInCommand(Tenant, Guid.NewGuid(), "SS-001", Guid.NewGuid(), SlotWorld.Audit()), default)).Error);
        Assert.True((await CardIn.Handle(new CardInCommand(Tenant, Guid.NewGuid(), "SS-001", _player, SlotWorld.Audit()), default)).IsSuccess);
        Assert.Equal(SlotErrors.PlayerHasOpenSession, (await CardIn.Handle(new CardInCommand(Tenant, Guid.NewGuid(), "SS-002", _player, SlotWorld.Audit()), default)).Error);
        _players.Restricted[Guid.Empty] = false;
        var other = Guid.NewGuid();
        _players.Restricted[other] = false;
        Assert.Equal(SlotErrors.MachineHasOpenSession, (await CardIn.Handle(new CardInCommand(Tenant, Guid.NewGuid(), "SS-001", other, SlotWorld.Audit()), default)).Error);
    }
}

public sealed class NexioAdapterTests
{
    private static readonly TenantId Tenant = SlotWorld.Tenant;
    private const string Feed = """
        {"readings":[
          {"machine":"NX-1","seq":"1","at":"2026-12-02T10:00:00Z","reset":false,"meters":{"TOTAL_IN":1000.5,"TOTAL_OUT":900,"JACKPOT":0,"GAMES":120}},
          {"machine":"NX-9","seq":"2","at":"2026-12-02T10:00:00Z","meters":{"TOTAL_IN":1,"TOTAL_OUT":1,"JACKPOT":0,"GAMES":1}},
          {"machine":"NX-1","seq":"3","at":"2026-12-02T11:00:00Z","meters":{"TOTAL_IN":-5,"TOTAL_OUT":1,"JACKPOT":0,"GAMES":1}},
          {"machine":"NX-1","at":"x","meters":{}}
        ]}
        """;

    [Fact]
    public void Parser_maps_vendor_codes_to_canonical_meters_and_counts_invalid_rows()
    {
        var result = NexioFeedParser.Parse(Feed);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Readings.Count);
        Assert.Equal(2, result.Value.InvalidCount);
        var r = result.Value.Readings[0];
        Assert.Equal((1000.5m, 900m, 0m, 120L), (r.CoinIn, r.CoinOut, r.Jackpot, r.GamesPlayed));
        Assert.Equal(SlotErrors.InvalidFeed, NexioFeedParser.Parse("not json").Error);
        Assert.Equal(SlotErrors.InvalidFeed, NexioFeedParser.Parse("{}").Error);
        Assert.Equal(SlotErrors.UnknownSource, new SlotDataSourceFactory().FromContent("Other", Feed).Error);
    }

    [Fact]
    public async Task Ingest_publishes_SlotMetersReportedV1_for_mapped_machines_only_and_never_twice()
    {
        var w = new SlotWorld();
        var maps = new FakeVendorMaps();
        var log = new FakeIngestLog();
        var audit = SlotWorld.Audit();
        var define = new DefineVendorMappingHandler(maps, w.Outbox, w.Uow, w.Clock);
        Assert.True((await define.Handle(new DefineVendorMappingCommand(Tenant, "Nexio", "NX-1", "ss-001", audit), default)).IsSuccess);
        Assert.Equal(SlotErrors.InvalidVendorMapping, (await define.Handle(new DefineVendorMappingCommand(Tenant, "Nexio", "", "SS-1", audit), default)).Error);
        Assert.Single(w.Outbox.Events.OfType<SlotChangedV1>(), e => e.Kind == "VendorMappingDefined" && e.Detail.Contains("NX-1") && e.Detail.Contains("SS-001"));

        var ingest = new IngestFeedHandler(new SlotDataSourceFactory(), maps, log, w.Outbox, w.Uow, w.Clock);
        var first = await ingest.Handle(new IngestFeedCommand(Tenant, "Nexio", Feed, audit), default);
        Assert.Equal(new IngestReport(1, 0, 1, 2), first.Value);
        var e = Assert.Single(w.Outbox.Events.OfType<SlotMetersReportedV1>());
        Assert.Equal(("Nexio", "Nexio:NX-1:1", "SS-001", 1000.5m), (e.Source, e.Reference, e.AssetNumber, e.CoinIn));

        var again = await ingest.Handle(new IngestFeedCommand(Tenant, "Nexio", Feed, audit), default);
        Assert.Equal(new IngestReport(0, 1, 1, 2), again.Value);
        Assert.Single(w.Outbox.Events.OfType<SlotMetersReportedV1>());
        Assert.Equal(SlotErrors.UnknownSource, (await ingest.Handle(new IngestFeedCommand(Tenant, "Other", Feed, audit), default)).Error);
    }
}
