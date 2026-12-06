using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Corrections;
using Sgt.Modules.Slot.Application.Incidents;
using Sgt.Modules.Slot.Application.Meters;
using Sgt.Modules.Slot.Application.Performance;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

/// <summary>docs/denetim/2026-12-06-veri-slot.md bulgularının düzeltme testleri.</summary>
public sealed class SlotAuditFixTests
{
    private const string Header = "asset_number,read_at,coin_in,coin_out,jackpot,games_played,reference,note\n";
    private readonly SlotWorld _w = new();

    private ImportReadingsHandler Importer() => new(_w.Recorder, _w.Outbox, _w.Uow, _w.Clock);

    private Task<Result<ImportReport>> Import(string csv) =>
        Importer().Handle(new ImportReadingsCommand(SlotWorld.Tenant, csv, SlotWorld.Audit()), default);

    [Fact]
    public async Task Csv_over_the_byte_limit_is_rejected_before_any_parsing()
    {
        _w.AddMachine();
        var big = Header + new string('x', ImportReadingsHandler.MaxBytes + 1);

        Assert.Equal(SlotErrors.CsvTooLarge, (await Import(big)).Error);
        Assert.Empty(_w.Ledger.Readings);
    }

    [Fact]
    public async Task Csv_rows_with_overlong_reference_or_note_become_row_errors_not_exceptions()
    {
        _w.AddMachine();
        _w.AddMachine("SS-002");
        var longRef = new string('r', 201);
        var longNote = new string('n', 501);
        var csv = Header
            + $"SS-001,{_w.Clock.UtcNow.AddHours(-3):O},1,1,0,1,{longRef},\n"
            + $"SS-001,{_w.Clock.UtcNow.AddHours(-2):O},1,1,0,1,ok-1,{longNote}\n"
            + $"SS-002,{_w.Clock.UtcNow.AddHours(-2):O},1,1,0,1,ok-2,kısa\n";

        var report = (await Import(csv)).Value;

        Assert.Equal(1, report.Imported);
        Assert.Equal(["Slot.ReferenceTooLong", "Slot.NoteTooLong"], report.Errors.Select(e => e.Code));
        Assert.Equal([2, 3], report.Errors.Select(e => e.Line));
    }

    [Fact]
    public async Task Csv_note_may_be_quoted_and_contain_commas_and_quotes()
    {
        _w.AddMachine();
        var csv = Header + $"SS-001,{_w.Clock.UtcNow.AddHours(-2):O},1,1,0,1,r-1,\"RAM clear, \"\"servis\"\", bakım\"\n";

        var report = (await Import(csv)).Value;

        Assert.Equal(1, report.Imported);
        Assert.Empty(report.Errors);
        Assert.Equal("RAM clear, \"servis\", bakım", _w.Ledger.Readings.Single().Reading.Reading.Note);
    }

    [Fact]
    public async Task Csv_quote_stuffed_cell_is_a_row_error_and_parses_in_linear_time()
    {
        _w.AddMachine();
        var stuffed = string.Concat(Enumerable.Repeat("a\"", 1_000_000)); // ~2 MB, 1 milyon tırnak
        var csv = Header + $"SS-001,{_w.Clock.UtcNow.AddHours(-2):O},1,1,0,1,r-1,{stuffed}\n";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var report = (await Import(csv)).Value;

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"yavaş: {watch.Elapsed}");
        Assert.Equal(0, report.Imported);
        Assert.Equal("Slot.InvalidCsvRow", Assert.Single(report.Errors).Code);
    }

    [Fact]
    public async Task Csv_unterminated_quote_is_a_row_error()
    {
        _w.AddMachine();
        var csv = Header + $"SS-001,{_w.Clock.UtcNow.AddHours(-2):O},1,1,0,1,r-1,\"açık kalan\n";

        var report = (await Import(csv)).Value;

        Assert.Equal(0, report.Imported);
        Assert.Equal("Slot.InvalidCsvRow", Assert.Single(report.Errors).Code);
    }

    [Fact]
    public async Task Import_writes_an_audit_event_before_rows_so_a_mid_import_failure_still_leaves_a_trace()
    {
        _w.AddMachine();
        var failing = new FailingOnSecondCommit();
        var recorder = new MeterRecorder(_w.Machines, _w.Ledger, new MeterAlertRaiser(_w.Alerts, failing, _w.Clock), _w.Outbox, failing);
        var handler = new ImportReadingsHandler(recorder, _w.Outbox, failing, _w.Clock);
        var csv = Header
            + $"SS-001,{_w.Clock.UtcNow.AddHours(-3):O},1,1,0,1,a-1,\n"
            + $"SS-001,{_w.Clock.UtcNow.AddHours(-2):O},2,1,0,1,a-2,\n";

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new ImportReadingsCommand(SlotWorld.Tenant, csv, SlotWorld.Audit()), default));

        Assert.Contains(_w.Outbox.Events.OfType<SlotChangedV1>(), e => e.Kind == "ReadingsImportStarted");
    }

    [Fact]
    public async Task Overlong_reference_or_note_is_a_validation_error_on_every_entry_path()
    {
        _w.AddMachine();
        var at = _w.Clock.UtcNow.AddHours(-1);
        var longRef = new string('r', 201);

        Assert.Equal(SlotErrors.ReferenceTooLong, (await _w.Record("SS-001", at, SlotWorld.Meters(1m, 0), longRef)).Error);
        Assert.Equal(SlotErrors.NoteTooLong, (await _w.Record("SS-001", at, SlotWorld.Meters(1m, 0), "ok", note: new string('n', 501))).Error);
        var open = new OpenIncidentHandler(_w.Machines, _w.Incidents, _w.Outbox, _w.Uow, _w.Clock);
        Assert.Equal(SlotErrors.ReferenceTooLong, (await open.Handle(new OpenIncidentCommand(SlotWorld.Tenant, "SS-001", IncidentKind.Fault, "x", longRef, SlotWorld.Audit()), default)).Error);
        var define = new Sgt.Modules.Slot.Application.Machines.DefineMachineHandler(_w.Machines, _w.Outbox, _w.Uow, _w.Clock);
        var tooLong = new string('l', 101);
        Assert.Equal(SlotErrors.MachineFieldTooLong, (await define.Handle(new Sgt.Modules.Slot.Application.Machines.DefineMachineCommand(SlotWorld.Tenant, "SS-009", tooLong, "B", "M", 0.05m, "TRY", 90m, SlotWorld.Audit()), default)).Error);
    }

    [Fact]
    public async Task Performance_does_not_silently_cut_the_machine_list_at_1000()
    {
        const int count = 1200;
        var at = _w.Clock.UtcNow.AddHours(-1);
        for (var i = 0; i < count; i++)
        {
            var machine = _w.AddMachine($"M-{i:D5}");
            var reading = machine.Record(new MeterReading(Guid.NewGuid(), at, SlotWorld.Meters(10m, 5m), ReadingMethod.Manual, $"p-{i}", false, null, SlotWorld.Audit()), _w.Clock.UtcNow).Value;
            _w.Ledger.Add(SlotWorld.Tenant, reading);
        }

        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, BusinessCalendar.TimeZone).DateTime);
        var report = (await new GetPerformanceHandler(_w.Machines, _w.Ledger).Handle(new GetPerformanceQuery(SlotWorld.Tenant, day, day), default)).Value;

        Assert.Equal(count, report.Rows.Count);
    }

    [Fact]
    public async Task Performance_with_too_many_result_rows_fails_instead_of_truncating()
    {
        var handler = new GetPerformanceHandler(_w.Machines, _w.Ledger) { MaxResultRows = 2 };
        var at = _w.Clock.UtcNow.AddHours(-1);
        for (var i = 0; i < 3; i++)
        {
            var machine = _w.AddMachine($"R-{i}");
            _w.Ledger.Add(SlotWorld.Tenant, machine.Record(new MeterReading(Guid.NewGuid(), at, SlotWorld.Meters(10m, 5m), ReadingMethod.Manual, $"q-{i}", false, null, SlotWorld.Audit()), _w.Clock.UtcNow).Value);
        }

        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, BusinessCalendar.TimeZone).DateTime);
        Assert.Equal(SlotErrors.ResultTooLarge, (await handler.Handle(new GetPerformanceQuery(SlotWorld.Tenant, day, day), default)).Error);
    }

    [Fact]
    public async Task Correction_list_loads_machines_in_one_batch_not_per_row()
    {
        var now = _w.Clock.UtcNow;
        var request = new RequestStateCorrectionHandler(_w.Machines, _w.Corrections, _w.Outbox, _w.Uow, _w.Guard);
        for (var i = 0; i < 3; i++)
        {
            _w.AddMachine($"C-{i}");
            await request.Handle(new RequestStateCorrectionCommand(SlotWorld.Tenant, $"C-{i}", now.AddHours(-1), SlotWorld.Meters(1m, 0), "n", $"c-{i}", SlotWorld.Audit()), default);
        }

        var before = _w.Machines.GetCalls;
        var views = await new ListStateCorrectionsHandler(_w.Corrections, _w.Machines, _w.Clock).Handle(new ListStateCorrectionsQuery(SlotWorld.Tenant), default);

        Assert.Equal(3, views.Count);
        Assert.Equal(before, _w.Machines.GetCalls);
        Assert.All(views, v => Assert.NotEqual(string.Empty, v.AssetNumber));
    }

    private sealed class FailingOnSecondCommit : ISlotUnitOfWork
    {
        private int _commits;

        public Task Commit(CancellationToken ct) => ++_commits >= 2 ? throw new InvalidOperationException("db down") : Task.CompletedTask;
    }
}
