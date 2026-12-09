using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Slot.Application.Alerts;
using Sgt.Modules.Slot.Application.Corrections;
using Sgt.Modules.Slot.Application.Incidents;
using Sgt.Modules.Slot.Application.Machines;
using Sgt.Modules.Slot.Application.Meters;
using Sgt.Modules.Slot.Application.Performance;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

public sealed class SlotHandlerTests
{
    private static readonly DateTimeOffset T0 = SlotWorld.T0;
    private readonly SlotWorld _w = new();

    [Fact]
    public async Task Define_rejects_duplicate_asset_and_audits_the_definition()
    {
        var handler = new DefineMachineHandler(_w.Machines, _w.Outbox, _w.Uow, _w.Clock);
        var command = new DefineMachineCommand(SlotWorld.Tenant, "SS-001", "Salon A", "Demo", "M1", 0.05m, "TRY", 92m, SlotWorld.Audit());

        Assert.True((await handler.Handle(command, default)).IsSuccess);
        Assert.Equal(SlotErrors.AssetNumberTaken, (await handler.Handle(command, default)).Error);
        Assert.Single(_w.Outbox.Events.OfType<SlotChangedV1>(), e => e.Kind == "MachineDefined");
    }

    [Fact]
    public async Task Every_accepted_reading_publishes_the_single_SlotMetersReportedV1_with_source_SSlot()
    {
        _w.AddMachine();

        foreach (var (method, i) in new[] { ReadingMethod.Manual, ReadingMethod.Import, ReadingMethod.Device }.Select((m, i) => (m, i)))
        {
            var result = await _w.Record("SS-001", T0.AddHours(i), SlotWorld.Meters(100m * (i + 1), 50m * (i + 1), 0, 10 * (i + 1)), $"ref-{i}", method: method);
            Assert.True(result.IsSuccess);
        }

        var events = _w.Outbox.Events.OfType<SlotMetersReportedV1>().ToList();
        Assert.Equal(3, events.Count);
        Assert.All(events, e => Assert.Equal("SSlot", e.Source));
        Assert.Equal(["ref-0", "ref-1", "ref-2"], events.Select(e => e.Reference));
        Assert.Equal(300m, events[2].CoinIn);
        Assert.Equal(3, _w.Outbox.Events.OfType<SlotChangedV1>().Count());
    }

    [Fact]
    public async Task Same_reference_is_idempotent_and_a_different_payload_is_a_mismatch()
    {
        _w.AddMachine();
        Assert.True((await _w.Record("SS-001", T0, SlotWorld.Meters(100m, 50m), "k1")).IsSuccess);

        Assert.True((await _w.Record("SS-001", T0, SlotWorld.Meters(100m, 50m), "k1")).IsSuccess);
        Assert.Single(_w.Ledger.Readings);
        Assert.Single(_w.Outbox.Events.OfType<SlotMetersReportedV1>());

        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await _w.Record("SS-001", T0, SlotWorld.Meters(999m, 50m), "k1")).Error);
        Assert.Equal(SlotErrors.ReferenceRequired, (await _w.Record("SS-001", T0.AddHours(1), SlotWorld.Meters(200m, 50m), " ")).Error);
        Assert.Equal(SlotErrors.MachineNotFound, (await _w.Record("NOPE", T0, SlotWorld.Meters(1m, 0), "k2")).Error);
    }

    [Fact]
    public async Task Backwards_counter_is_rejected_raises_one_alert_and_publishes_nothing()
    {
        _w.AddMachine();
        await _w.Record("SS-001", T0, SlotWorld.Meters(1_000m, 800m, games: 100), "a");
        var before = _w.Outbox.Events.Count;

        var first = await _w.Record("SS-001", T0.AddHours(1), SlotWorld.Meters(900m, 800m, games: 100), "b");
        var repeat = await _w.Record("SS-001", T0.AddHours(1), SlotWorld.Meters(900m, 800m, games: 100), "b2");

        Assert.Equal(SlotErrors.MeterWentBackwards, first.Error);
        Assert.Equal(SlotErrors.MeterWentBackwards, repeat.Error);
        Assert.Single(_w.Alerts.Items);
        Assert.Contains("coin_in", _w.Alerts.Items[0].Detail, StringComparison.Ordinal);
        Assert.Equal(before, _w.Outbox.Events.Count);
        Assert.Single(_w.Ledger.Readings);
    }

    [Fact]
    public async Task Acknowledging_an_alert_is_audited_once()
    {
        _w.AddMachine();
        await _w.Record("SS-001", T0, SlotWorld.Meters(1_000m, 800m), "a");
        await _w.Record("SS-001", T0.AddHours(1), SlotWorld.Meters(10m, 800m), "b");
        var handler = new AcknowledgeAlertHandler(_w.Alerts, _w.Outbox, _w.Uow, _w.Clock);
        var alert = _w.Alerts.Items.Single();

        Assert.True((await handler.Handle(new AcknowledgeAlertCommand(SlotWorld.Tenant, alert.Id, SlotWorld.Audit()), default)).IsSuccess);
        Assert.True((await handler.Handle(new AcknowledgeAlertCommand(SlotWorld.Tenant, alert.Id, SlotWorld.Audit()), default)).IsSuccess);
        Assert.False(alert.IsOpen);
        Assert.Single(_w.Outbox.Events.OfType<SlotChangedV1>(), e => e.Kind == "AlertAcknowledged");
        Assert.Equal(SlotErrors.AlertNotFound, (await handler.Handle(new AcknowledgeAlertCommand(SlotWorld.Tenant, Guid.NewGuid(), SlotWorld.Audit()), default)).Error);
        var open = await new ListAlertsHandler(_w.Alerts).Handle(new ListAlertsQuery(SlotWorld.Tenant), default);
        Assert.Empty(open);
    }

    [Fact]
    public async Task Csv_import_reports_each_row_and_a_second_upload_creates_nothing_new()
    {
        _w.AddMachine();
        var handler = new ImportReadingsHandler(_w.Recorder, _w.Outbox, _w.Uow, _w.Clock);
        const string csv = "asset_number,read_at,coin_in,coin_out,jackpot,games_played,drop\n"
            + "SS-001,2026-12-01T08:00:00Z,1000.00,800.00,0,100,300\n"
            + "SS-001,2026-12-01T09:00:00Z,900.00,800.00,0,100,300\n"
            + "NOPE,2026-12-01T09:00:00Z,1,1,0,1,0\n"
            + "SS-001,not-a-date,1,1,0,1,0\n";

        var first = (await handler.Handle(new ImportReadingsCommand(SlotWorld.Tenant, csv, SlotWorld.Audit()), default)).Value;
        var second = (await handler.Handle(new ImportReadingsCommand(SlotWorld.Tenant, csv, SlotWorld.Audit()), default)).Value;

        Assert.Equal(1, first.Imported);
        Assert.Equal([3, 4, 5], first.Errors.Select(e => e.Line));
        Assert.Equal("Slot.MeterWentBackwards", first.Errors[0].Code);
        Assert.Equal(1, second.Imported); // aynı referans: başarı döner, yeni okuma yok
        Assert.Single(_w.Ledger.Readings);
        Assert.Equal(2, _w.Outbox.Events.OfType<SlotChangedV1>().Count(e => e.Kind == "ReadingsImported"));
    }

    [Fact]
    public async Task Csv_import_requires_the_listed_columns_and_a_row_limit()
    {
        var handler = new ImportReadingsHandler(_w.Recorder, _w.Outbox, _w.Uow, _w.Clock);

        Assert.Equal(SlotErrors.InvalidCsv, (await handler.Handle(new ImportReadingsCommand(SlotWorld.Tenant, "asset_number,coin_in\nSS-001,5", SlotWorld.Audit()), default)).Error);
        var tooMany = "asset_number,read_at,coin_in,coin_out,jackpot,games_played\n" + string.Concat(Enumerable.Repeat("SS-001,2026-12-01T08:00:00Z,1,1,0,1\n", ImportReadingsHandler.MaxRows + 1));
        Assert.Equal(SlotErrors.InvalidCsv, (await handler.Handle(new ImportReadingsCommand(SlotWorld.Tenant, tooMany, SlotWorld.Audit()), default)).Error);
    }

    [Fact]
    public async Task Adjustment_is_idempotent_and_changes_the_day_figures_without_touching_readings()
    {
        var machine = _w.AddMachine(theoreticalHold: 10m);
        var day = new DateOnly(2026, 12, 1);
        var at = BusinessDay.For(day).Start.AddHours(12);
        await _w.Record("SS-001", at, SlotWorld.Meters(1_000m, 800m, 0, 100), "a");
        var adjust = new RecordAdjustmentHandler(_w.Machines, _w.Ledger, _w.Outbox, _w.Uow, _w.Clock);
        var command = new RecordAdjustmentCommand(SlotWorld.Tenant, "SS-001", day, SlotWorld.Meters(-100m, 0), "sayaç yanlış okunmuş", "adj-1", SlotWorld.Audit());

        Assert.True((await adjust.Handle(command, default)).IsSuccess);
        Assert.True((await adjust.Handle(command, default)).IsSuccess);
        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await adjust.Handle(command with { Delta = SlotWorld.Meters(-50m, 0) }, default)).Error);
        Assert.Single(_w.Ledger.Adjustments);

        var report = (await new GetPerformanceHandler(_w.Machines, _w.Ledger).Handle(new GetPerformanceQuery(SlotWorld.Tenant, day, day), default)).Value;
        var row = Assert.Single(report.Rows);
        Assert.Equal(machine.Id, row.MachineId);
        Assert.Equal(900m, row.CoinIn);
        Assert.Equal(100m, row.Win);
        Assert.Equal(11.11m, row.HoldPercent);
        Assert.Equal(90m, row.TheoreticalWin);
        Assert.Equal(10m, row.Variance);
        Assert.Single(_w.Ledger.Readings);
    }

    [Fact]
    public async Task Performance_groups_by_machine_and_business_day_with_currency_totals()
    {
        _w.AddMachine("SS-001", 10m);
        _w.AddMachine("SS-002", 10m);
        var day1 = new DateOnly(2026, 12, 1);
        var day2 = new DateOnly(2026, 12, 2);
        foreach (var asset in new[] { "SS-001", "SS-002" })
        {
            await _w.Record(asset, BusinessDay.For(day1).Start.AddHours(23), SlotWorld.Meters(1_000m, 900m, 0, 100, 300m), $"{asset}-1");
            await _w.Record(asset, BusinessDay.For(day2).Start.AddHours(23), SlotWorld.Meters(3_000m, 2_700m, 100m, 260, 700m), $"{asset}-2");
        }

        var report = (await new GetPerformanceHandler(_w.Machines, _w.Ledger).Handle(new GetPerformanceQuery(SlotWorld.Tenant, day1, day2), default)).Value;

        Assert.Equal(4, report.Rows.Count);
        var d2 = report.Rows.First(r => r.AssetNumber == "SS-001" && r.Date == day2);
        Assert.Equal(2_000m, d2.CoinIn);
        Assert.Equal(1_800m, d2.CoinOut);
        Assert.Equal(100m, d2.Jackpot);
        Assert.Equal(100m, d2.Win);
        Assert.Equal(5m, d2.HoldPercent);
        Assert.Equal(400m, d2.Drop);
        var total = Assert.Single(report.Totals);
        Assert.Equal("TRY", total.Currency);
        Assert.Equal(6_000m, total.CoinIn);
        Assert.Equal(600m, total.TheoreticalWin);
    }

    [Fact]
    public async Task Performance_range_is_limited_to_31_days()
    {
        var handler = new GetPerformanceHandler(_w.Machines, _w.Ledger);
        var day = new DateOnly(2026, 12, 1);

        Assert.Equal(SlotErrors.InvalidRange, (await handler.Handle(new GetPerformanceQuery(SlotWorld.Tenant, day, day.AddDays(31)), default)).Error);
        Assert.Equal(SlotErrors.InvalidRange, (await handler.Handle(new GetPerformanceQuery(SlotWorld.Tenant, day, day.AddDays(-1)), default)).Error);
        Assert.True((await handler.Handle(new GetPerformanceQuery(SlotWorld.Tenant, day, day.AddDays(30)), default)).IsSuccess);
    }

    [Fact]
    public async Task Incident_open_is_idempotent_and_close_is_audited()
    {
        _w.AddMachine();
        var open = new OpenIncidentHandler(_w.Machines, _w.Incidents, _w.Outbox, _w.Uow, _w.Clock);
        var command = new OpenIncidentCommand(SlotWorld.Tenant, "SS-001", IncidentKind.Maintenance, "Rutin bakım", "inc-1", SlotWorld.Audit());

        var id = (await open.Handle(command, default)).Value;
        Assert.Equal(id, (await open.Handle(command, default)).Value);
        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await open.Handle(command with { Description = "başka" }, default)).Error);
        Assert.Single(_w.Incidents.Items);

        var close = new CloseIncidentHandler(_w.Incidents, _w.Outbox, _w.Uow, _w.Clock);
        Assert.True((await close.Handle(new CloseIncidentCommand(SlotWorld.Tenant, id, "Tamamlandı", SlotWorld.Audit()), default)).IsSuccess);
        Assert.Equal(SlotErrors.IncidentAlreadyClosed, (await close.Handle(new CloseIncidentCommand(SlotWorld.Tenant, id, "tekrar", SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.IncidentNotFound, (await close.Handle(new CloseIncidentCommand(SlotWorld.Tenant, Guid.NewGuid(), "x", SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.MachineNotFound, (await open.Handle(command with { AssetNumber = "NOPE" }, default)).Error);
        Assert.Empty(await new ListIncidentsHandler(_w.Incidents).Handle(new ListIncidentsQuery(SlotWorld.Tenant, null, OpenOnly: true), default));
    }

    [Fact]
    public async Task Tenants_are_isolated()
    {
        _w.AddMachine();
        var other = new TenantId(Guid.NewGuid());

        var result = await _w.Recorder.Record(
            other, new MeterReadingInput("SS-001", T0, SlotWorld.Meters(1m, 0), ReadingMethod.Manual, "x", false, null), SlotWorld.Audit(), new RecordOptions(true), default);

        Assert.Equal(SlotErrors.MachineNotFound, result.Error);
        Assert.Empty(await new ListMachinesHandler(_w.Machines).Handle(new ListMachinesQuery(other), default));
    }

    [Fact]
    public async Task Future_and_ancient_readings_are_rejected_by_every_entry_path_including_csv_rows()
    {
        _w.AddMachine();
        var future = _w.Clock.UtcNow.AddHours(1);

        Assert.Equal(SlotErrors.ReadingInFuture, (await _w.Record("SS-001", future, SlotWorld.Meters(1m, 0), "f", method: ReadingMethod.Device)).Error);
        Assert.Equal(SlotErrors.ReadingTooOld, (await _w.Record("SS-001", _w.Clock.UtcNow.AddDays(-400), SlotWorld.Meters(1m, 0), "o")).Error);
        var csv = $"asset_number,read_at,coin_in,coin_out,jackpot,games_played\nSS-001,{future:O},1,0,0,1\nSS-001,{_w.Clock.UtcNow.AddHours(-1):O},1,0,0,1\n";
        var report = (await new ImportReadingsHandler(_w.Recorder, _w.Outbox, _w.Uow, _w.Clock).Handle(new ImportReadingsCommand(SlotWorld.Tenant, csv, SlotWorld.Audit()), default)).Value;

        Assert.Equal(1, report.Imported);
        Assert.Equal("Slot.ReadingInFuture", Assert.Single(report.Errors).Code);
        Assert.Single(_w.Ledger.Readings);
    }

    private RequestStateCorrectionHandler RequestHandler() => new(_w.Machines, _w.Corrections, _w.Outbox, _w.Uow, _w.Guard);

    private DecideStateCorrectionHandler DecideHandler() => new(_w.Machines, _w.Corrections, _w.Outbox, _w.Uow, _w.Guard);

    [Fact]
    public async Task State_correction_needs_a_second_user_and_unblocks_the_machine()
    {
        var machine = _w.AddMachine();
        var now = _w.Clock.UtcNow;
        await _w.Record("SS-001", now.AddHours(-1), SlotWorld.Meters(500m, 400m), "good");
        var maker = SlotWorld.Audit();
        var command = new RequestStateCorrectionCommand(SlotWorld.Tenant, "SS-001", now.AddHours(-3), SlotWorld.Meters(300m, 200m), "hatalı okuma", "corr-1", maker, SupersedesReadings: true);

        var id = (await RequestHandler().Handle(command, default)).Value;
        Assert.Equal(id, (await RequestHandler().Handle(command, default)).Value);
        Assert.Equal(SlotErrors.DuplicateRequestMismatch, (await RequestHandler().Handle(command with { NewMeters = SlotWorld.Meters(1m, 0) }, default)).Error);
        Assert.Equal(SlotErrors.MachineNotFound, (await RequestHandler().Handle(command with { AssetNumber = "NOPE" }, default)).Error);

        Assert.Equal(FourEyesDecision.SameUser, (await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, true, maker), default)).Error);
        Assert.Equal(now.AddHours(-1), machine.LastReadAt);

        Assert.True((await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, true, SlotWorld.Audit()), default)).IsSuccess);
        Assert.Equal(now.AddHours(-3), machine.LastReadAt);
        Assert.Equal(FourEyesDecision.AlreadyDecided, (await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, true, SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.CorrectionNotFound, (await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, Guid.NewGuid(), true, SlotWorld.Audit()), default)).Error);
        Assert.Equal(["StateCorrectionRequested", "StateCorrectionApproved"], _w.Outbox.Events.OfType<SlotChangedV1>().Select(e => e.Kind).Where(k => k.StartsWith("StateCorrection", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Rolling_back_before_the_last_recorded_reading_needs_an_explicit_acknowledgement()
    {
        _w.AddMachine();
        var now = _w.Clock.UtcNow;
        await _w.Record("SS-001", now.AddHours(-1), SlotWorld.Meters(500m, 400m), "good");
        var command = new RequestStateCorrectionCommand(SlotWorld.Tenant, "SS-001", now.AddHours(-3), SlotWorld.Meters(300m, 200m), "n", "corr-b", SlotWorld.Audit());

        Assert.Equal(SlotErrors.CorrectionBeforeLastReading, (await RequestHandler().Handle(command, default)).Error);
        Assert.True((await RequestHandler().Handle(command with { SupersedesReadings = true }, default)).IsSuccess);
        Assert.True((await RequestHandler().Handle(command with { NewLastReadAt = now, Reference = "corr-c" }, default)).IsSuccess);
    }

    [Fact]
    public async Task Approval_fails_with_conflict_when_the_machine_changed_after_the_request()
    {
        var machine = _w.AddMachine();
        var now = _w.Clock.UtcNow;
        await _w.Record("SS-001", now.AddHours(-2), SlotWorld.Meters(500m, 400m), "good");
        var id = (await RequestHandler().Handle(new RequestStateCorrectionCommand(
            SlotWorld.Tenant, "SS-001", now.AddHours(-2), SlotWorld.Meters(500m, 400m), "n", "corr-t", SlotWorld.Audit()), default)).Value;
        var before = await new ListStateCorrectionsHandler(_w.Corrections, _w.Machines, _w.Clock).Handle(new ListStateCorrectionsQuery(SlotWorld.Tenant), default);
        Assert.False(Assert.Single(before).IsStale);

        await _w.Record("SS-001", now.AddHours(-1), SlotWorld.Meters(700m, 500m), "newer");

        var view = Assert.Single(await new ListStateCorrectionsHandler(_w.Corrections, _w.Machines, _w.Clock).Handle(new ListStateCorrectionsQuery(SlotWorld.Tenant), default));
        Assert.True(view.IsStale);
        Assert.Equal(now.AddHours(-1), view.CurrentLastReadAt);
        Assert.Equal(700m, view.CurrentMeters!.CoinIn);
        Assert.Equal(now.AddHours(-2), view.ProposedLastReadAt);
        var result = await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, true, SlotWorld.Audit()), default);
        Assert.Equal(SlotErrors.MachineChangedSinceRequest, result.Error);
        Assert.Equal(ErrorKind.Conflict, result.Error.Kind);
        Assert.Equal(now.AddHours(-1), machine.LastReadAt);
    }

    [Fact]
    public async Task Pending_correction_expires_after_24_hours()
    {
        _w.AddMachine();
        var now = _w.Clock.UtcNow;
        await _w.Record("SS-001", now.AddHours(-2), SlotWorld.Meters(500m, 400m), "good");
        var id = (await RequestHandler().Handle(new RequestStateCorrectionCommand(
            SlotWorld.Tenant, "SS-001", now.AddHours(-2), SlotWorld.Meters(500m, 400m), "n", "corr-e", SlotWorld.Audit()), default)).Value;

        _w.Clock.UtcNow = now.AddHours(25);

        Assert.Empty(await new ListStateCorrectionsHandler(_w.Corrections, _w.Machines, _w.Clock).Handle(new ListStateCorrectionsQuery(SlotWorld.Tenant), default));
        Assert.Equal(SlotErrors.CorrectionExpired, (await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, true, SlotWorld.Audit()), default)).Error);
        Assert.Equal(SlotErrors.CorrectionExpired, (await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, false, SlotWorld.Audit()), default)).Error);
    }

    [Fact]
    public async Task Rejected_correction_leaves_the_machine_unchanged()
    {
        var machine = _w.AddMachine();
        var now = _w.Clock.UtcNow;
        await _w.Record("SS-001", now.AddHours(-1), SlotWorld.Meters(500m, 400m), "good");
        var id = (await RequestHandler().Handle(new RequestStateCorrectionCommand(
            SlotWorld.Tenant, "SS-001", now.AddHours(-3), SlotWorld.Meters(300m, 200m), "n", "corr-2", SlotWorld.Audit(), SupersedesReadings: true), default)).Value;

        Assert.True((await DecideHandler().Handle(new DecideStateCorrectionCommand(SlotWorld.Tenant, id, false, SlotWorld.Audit()), default)).IsSuccess);

        Assert.Equal(now.AddHours(-1), machine.LastReadAt);
        Assert.Empty(await new ListStateCorrectionsHandler(_w.Corrections, _w.Machines, _w.Clock).Handle(new ListStateCorrectionsQuery(SlotWorld.Tenant), default));
    }
}
