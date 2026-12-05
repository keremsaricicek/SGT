using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Tests;

public sealed class SlotMachineTests
{
    private static readonly DateTimeOffset T0 = SlotWorld.T0;

    private static SlotMachine NewMachine() =>
        SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "ss-001", "Salon A", "Demo Gaming", "M1", 0.01m, "TRY", 92m).Value;

    private static MeterReading Reading(DateTimeOffset at, SlotMeters meters, bool reset = false, string? note = null, string reference = "r") =>
        new(Guid.NewGuid(), at, meters, ReadingMethod.Manual, reference, reset, note, SlotWorld.Audit());

    [Fact]
    public void Definition_is_validated()
    {
        Assert.True(SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "A-1", "Salon", "IGT", "X", 0.01m, "TRY", 92m).IsSuccess);
        Assert.Equal(SlotErrors.InvalidAssetNumber, SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "", "S", "I", "X", 0.01m, "TRY", 92m).Error);
        Assert.Equal(SlotErrors.InvalidDenomination, SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "A-1", "S", "I", "X", 0m, "TRY", 92m).Error);
        Assert.Equal(SlotErrors.InvalidTheoreticalHold, SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "A-1", "S", "I", "X", 0.01m, "TRY", 101m).Error);
        Assert.Equal(SlotErrors.InvalidTheoreticalHold, SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "A-1", "S", "I", "X", 0.01m, "TRY", 92.123m).Error);
        Assert.Equal(SlotErrors.UnsupportedCurrency, SlotMachine.Define(Guid.NewGuid(), SlotWorld.Tenant, "A-1", "S", "I", "X", 0.01m, "JPY", 92m).Error);
    }

    [Fact]
    public void Readings_grow_and_produce_deltas_including_drop()
    {
        var machine = NewMachine();
        var first = machine.Record(Reading(T0, SlotWorld.Meters(1_000m, 800m, 0, 100, 400m))).Value;
        var second = machine.Record(Reading(T0.AddHours(1), SlotWorld.Meters(1_500m, 1_100m, 50m, 160, 600m), reference: "r2")).Value;

        Assert.Equal(SlotWorld.Meters(1_000m, 800m, 0, 100, 400m), first.Delta);
        Assert.Equal(SlotWorld.Meters(500m, 300m, 50m, 60, 200m), second.Delta);
        Assert.Equal(150m, second.Delta.MachineWin);
    }

    [Fact]
    public void Backwards_counter_and_non_increasing_time_are_rejected_without_changing_state()
    {
        var machine = NewMachine();
        machine.Record(Reading(T0, SlotWorld.Meters(1_000m, 800m)));

        Assert.Equal(SlotErrors.MeterWentBackwards, machine.Record(Reading(T0.AddHours(1), SlotWorld.Meters(900m, 800m), reference: "b")).Error);
        Assert.Equal(SlotErrors.ReadingNotAfterPrevious, machine.Record(Reading(T0, SlotWorld.Meters(2_000m, 800m), reference: "d")).Error);
        Assert.Equal(T0, machine.LastReadAt);
        Assert.Equal(1_000m, machine.LastMeters!.CoinIn);
    }

    [Fact]
    public void Reset_needs_a_note_and_restarts_the_delta_from_the_new_value()
    {
        var machine = NewMachine();
        machine.Record(Reading(T0, SlotWorld.Meters(1_000m, 800m)));

        Assert.Equal(SlotErrors.ResetNoteRequired, machine.Record(Reading(T0.AddHours(1), SlotWorld.Meters(10m, 5m), reset: true, reference: "x")).Error);
        var afterReset = machine.Record(Reading(T0.AddHours(1), SlotWorld.Meters(10m, 5m), reset: true, note: "RAM clear", reference: "y")).Value;

        Assert.Equal(SlotWorld.Meters(10m, 5m), afterReset.Delta);
    }

    [Fact]
    public void Meters_must_be_non_negative_with_two_decimals()
    {
        var machine = NewMachine();
        Assert.Equal(SlotErrors.InvalidMeters, machine.Record(Reading(T0, SlotWorld.Meters(-1m, 0))).Error);
        Assert.Equal(SlotErrors.InvalidMeters, machine.Record(Reading(T0, SlotWorld.Meters(1.234m, 0))).Error);
        Assert.Equal(SlotErrors.InvalidMeters, machine.Record(Reading(T0, SlotWorld.Meters(1m, 0, drop: -5m))).Error);
    }

    [Fact]
    public void Performance_figures_use_decimal_rounding_and_handle_zero_coin_in()
    {
        var figures = new PerformanceFigures(SlotWorld.Meters(1_000m, 880m, 20m, 500), 10m);
        Assert.Equal(100m, figures.Win);
        Assert.Equal(10m, figures.ActualHoldPercent);
        Assert.Equal(100m, figures.TheoreticalWin);
        Assert.Equal(0m, figures.Variance);

        var thirds = new PerformanceFigures(SlotWorld.Meters(3m, 2m), 33.33m);
        Assert.Equal(33.33m, thirds.ActualHoldPercent);

        Assert.Null(new PerformanceFigures(SlotMeters.Zero, 10m).ActualHoldPercent);
    }

    [Fact]
    public void Adjustment_needs_note_reference_and_a_nonzero_valid_delta()
    {
        var delta = SlotWorld.Meters(-100m, 0);
        var day = new DateOnly(2026, 12, 1);
        Assert.True(MeterAdjustment.Create(SlotWorld.Tenant, Guid.NewGuid(), day, delta, "yanlış giriş", "adj-1", SlotWorld.Audit(), T0).IsSuccess);
        Assert.Equal(SlotErrors.AdjustmentNoteRequired, MeterAdjustment.Create(SlotWorld.Tenant, Guid.NewGuid(), day, delta, " ", "adj-1", SlotWorld.Audit(), T0).Error);
        Assert.Equal(SlotErrors.ReferenceRequired, MeterAdjustment.Create(SlotWorld.Tenant, Guid.NewGuid(), day, delta, "n", "", SlotWorld.Audit(), T0).Error);
        Assert.Equal(SlotErrors.AdjustmentEmpty, MeterAdjustment.Create(SlotWorld.Tenant, Guid.NewGuid(), day, SlotMeters.Zero, "n", "r", SlotWorld.Audit(), T0).Error);
        Assert.Equal(SlotErrors.AdjustmentEmpty, MeterAdjustment.Create(SlotWorld.Tenant, Guid.NewGuid(), day, SlotWorld.Meters(0.001m, 0), "n", "r", SlotWorld.Audit(), T0).Error);
    }

    [Fact]
    public void Incident_closes_once_with_a_resolution()
    {
        var incident = MachineIncident.Open(SlotWorld.Tenant, Guid.NewGuid(), IncidentKind.Fault, "Ekran açılmıyor", "inc-1", SlotWorld.Audit(), T0).Value;

        Assert.Equal(SlotErrors.ResolutionRequired, incident.Close(" ", SlotWorld.Audit(), T0).Error);
        Assert.True(incident.Close("Kart değişti", SlotWorld.Audit(), T0.AddHours(2)).IsSuccess);
        Assert.False(incident.IsOpen);
        Assert.Equal(SlotErrors.IncidentAlreadyClosed, incident.Close("tekrar", SlotWorld.Audit(), T0.AddHours(3)).Error);
        Assert.Equal(SlotErrors.InvalidIncident, MachineIncident.Open(SlotWorld.Tenant, Guid.NewGuid(), IncidentKind.Fault, "", "inc-2", SlotWorld.Audit(), T0).Error);
    }
}
