using Sgt.BuildingBlocks;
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
    public void Reading_time_must_be_within_the_allowed_window()
    {
        var now = T0.AddDays(2);
        var machine = NewMachine();

        Assert.Equal(SlotErrors.ReadingInFuture, machine.Record(Reading(now.AddMinutes(6), SlotWorld.Meters(1m, 0), reference: "f"), now).Error);
        Assert.Equal(SlotErrors.ReadingInFuture, machine.Record(Reading(now.AddYears(5), SlotWorld.Meters(1m, 0), reference: "f2"), now).Error);
        Assert.Equal(SlotErrors.ReadingTooOld, machine.Record(Reading(now.AddDays(-366), SlotWorld.Meters(1m, 0), reference: "o"), now).Error);
        Assert.Null(machine.LastReadAt);
        Assert.True(machine.Record(Reading(now.AddMinutes(5), SlotWorld.Meters(1m, 0), reference: "ok1"), now).IsSuccess);
        Assert.True(NewMachine().Record(Reading(now.AddDays(-365), SlotWorld.Meters(1m, 0), reference: "ok2"), now).IsSuccess);
    }

    [Fact]
    public void A_far_future_reading_cannot_poison_the_last_read_time()
    {
        var now = T0.AddDays(2);
        var machine = NewMachine();
        machine.Record(Reading(now.AddHours(-1), SlotWorld.Meters(100m, 50m), reference: "good"), now);

        machine.Record(Reading(now.AddYears(10), SlotWorld.Meters(200m, 100m), reference: "bad"), now);

        Assert.True(machine.Record(Reading(now, SlotWorld.Meters(150m, 70m), reference: "next"), now).IsSuccess);
    }

    [Fact]
    public void State_correction_is_validated_snapshotted_and_applied_only_after_a_different_user_decides()
    {
        var now = T0.AddDays(2);
        var machine = NewMachine();
        machine.Rec(Reading(now.AddHours(-1), SlotWorld.Meters(500m, 400m)));
        var latest = machine.LastReadAt;
        var maker = SlotWorld.Audit();
        StateCorrection Req(DateTimeOffset at, bool supersedes, string note = "hatalı okuma", string reference = "c1") =>
            StateCorrection.Request(machine, latest, at, SlotWorld.Meters(300m, 200m), supersedes, note, reference, maker, now).Value;

        Assert.Equal(SlotErrors.InvalidCorrectionState, StateCorrection.Request(machine, latest, now.AddYears(1), SlotWorld.Meters(1m, 0), true, "n", "c1", maker, now).Error);
        Assert.Equal(SlotErrors.CorrectionNoteRequired, StateCorrection.Request(machine, latest, now, SlotWorld.Meters(1m, 0), true, " ", "c1", maker, now).Error);
        Assert.Equal(SlotErrors.CorrectionBeforeLastReading, StateCorrection.Request(machine, latest, now.AddHours(-2), SlotWorld.Meters(1m, 0), false, "n", "c1", maker, now).Error);

        var request = Req(now.AddHours(-2), supersedes: true);
        Assert.Equal(latest, request.Snapshot.LastReadAt);
        Assert.Equal(now.AddHours(24), request.ExpiresAt);
        Assert.Equal(FourEyesDecision.SameUser, request.CanDecide(maker.Actor, now).Error);
        Assert.Equal(SlotErrors.CorrectionExpired, request.CanDecide(UserId.New(), now.AddHours(25)).Error);
        Assert.True(request.CheckStillApplicable(machine, latest).IsSuccess);

        machine.Rec(Reading(now, SlotWorld.Meters(600m, 450m), reference: "later"));
        Assert.Equal(SlotErrors.MachineChangedSinceRequest, request.CheckStillApplicable(machine, now).Error);

        var fresh = Req(now.AddHours(-2), supersedes: true, reference: "c2");
        Assert.True(fresh.Decide(SlotWorld.Audit(), approve: true, now).IsSuccess);
        Assert.Equal(FourEyesDecision.AlreadyDecided, fresh.CanDecide(UserId.New(), now).Error);
        Assert.True(machine.ApplyCorrectedState(fresh.NewLastReadAt, fresh.NewMeters, now).IsSuccess);
        Assert.Equal(fresh.NewLastReadAt, machine.LastReadAt);
        Assert.Equal(SlotErrors.InvalidCorrectionState, machine.ApplyCorrectedState(now.AddYears(1), SlotMeters.Zero, now).Error);
    }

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
        var first = machine.Rec(Reading(T0, SlotWorld.Meters(1_000m, 800m, 0, 100, 400m))).Value;
        var second = machine.Rec(Reading(T0.AddHours(1), SlotWorld.Meters(1_500m, 1_100m, 50m, 160, 600m), reference: "r2")).Value;

        Assert.Equal(SlotWorld.Meters(1_000m, 800m, 0, 100, 400m), first.Delta);
        Assert.Equal(SlotWorld.Meters(500m, 300m, 50m, 60, 200m), second.Delta);
        Assert.Equal(150m, second.Delta.MachineWin);
    }

    [Fact]
    public void Backwards_counter_and_non_increasing_time_are_rejected_without_changing_state()
    {
        var machine = NewMachine();
        machine.Rec(Reading(T0, SlotWorld.Meters(1_000m, 800m)));

        Assert.Equal(SlotErrors.MeterWentBackwards, machine.Rec(Reading(T0.AddHours(1), SlotWorld.Meters(900m, 800m), reference: "b")).Error);
        Assert.Equal(SlotErrors.ReadingNotAfterPrevious, machine.Rec(Reading(T0, SlotWorld.Meters(2_000m, 800m), reference: "d")).Error);
        Assert.Equal(T0, machine.LastReadAt);
        Assert.Equal(1_000m, machine.LastMeters!.CoinIn);
    }

    [Fact]
    public void Reset_needs_a_note_and_restarts_the_delta_from_the_new_value()
    {
        var machine = NewMachine();
        machine.Rec(Reading(T0, SlotWorld.Meters(1_000m, 800m)));

        Assert.Equal(SlotErrors.ResetNoteRequired, machine.Rec(Reading(T0.AddHours(1), SlotWorld.Meters(10m, 5m), reset: true, reference: "x")).Error);
        var afterReset = machine.Rec(Reading(T0.AddHours(1), SlotWorld.Meters(10m, 5m), reset: true, note: "RAM clear", reference: "y")).Value;

        Assert.Equal(SlotWorld.Meters(10m, 5m), afterReset.Delta);
    }

    [Fact]
    public void Meters_must_be_non_negative_with_two_decimals()
    {
        var machine = NewMachine();
        Assert.Equal(SlotErrors.InvalidMeters, machine.Rec(Reading(T0, SlotWorld.Meters(-1m, 0))).Error);
        Assert.Equal(SlotErrors.InvalidMeters, machine.Rec(Reading(T0, SlotWorld.Meters(1.234m, 0))).Error);
        Assert.Equal(SlotErrors.InvalidMeters, machine.Rec(Reading(T0, SlotWorld.Meters(1m, 0, drop: -5m))).Error);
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

internal static class MachineTestExtensions
{
    public static Result<RecordedReading> Rec(this SlotMachine machine, MeterReading reading) => machine.Record(reading, SlotWorld.T0.AddDays(2));
}
