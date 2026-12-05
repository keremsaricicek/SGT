using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Tests;

/// <summary>Spec 043: kat hizmetleri geçişleri, bakım talebi, hizmet rezervasyonu (alan kuralları).</summary>
public sealed class OperationsTests
{
    private static Room NewRoom(HousekeepingStatus status = HousekeepingStatus.Dirty) =>
        Room.Restore(Guid.NewGuid(), T.Tenant, "101", 1, Guid.NewGuid(), status, null);

    [Fact]
    public void Cleaning_flow_requires_order_and_a_different_inspector()
    {
        var room = NewRoom();
        var cleaner = UserId.New();
        Assert.True(room.FinishCleaning(T.Audit(cleaner), T.Now).IsFailure);
        Assert.True(room.StartCleaning(T.Audit(cleaner), T.Now).IsSuccess);
        Assert.True(room.StartCleaning(T.Audit(cleaner), T.Now).IsFailure);
        Assert.True(room.FinishCleaning(T.Audit(cleaner), T.Now).IsSuccess);
        Assert.False(room.Status == HousekeepingStatus.Inspected);
        Assert.Equal(HotelErrors.InspectorMustDiffer, room.Inspect(T.Audit(cleaner), T.Now).Error);
        Assert.True(room.Inspect(T.Audit(), T.Now).IsSuccess);
        Assert.True(room.IsSellable);
        room.MarkDirty(T.Audit(), T.Now);
        Assert.Equal(HousekeepingStatus.Dirty, room.Status);
    }

    [Fact]
    public void Out_of_order_blocks_selling_and_returns_dirty()
    {
        var room = NewRoom(HousekeepingStatus.Inspected);
        room.TakeOutOfOrder("bakım", T.Audit(), T.Now);
        Assert.False(room.IsSellable);
        Assert.True(room.StartCleaning(T.Audit(), T.Now).IsFailure);
        room.ReturnToService("bakım", T.Audit(), T.Now);
        Assert.Equal(HousekeepingStatus.Dirty, room.Status);
    }

    [Fact]
    public void Maintenance_needs_room_or_area_and_valid_description()
    {
        var a = T.Audit();
        Assert.True(MaintenanceRequest.Create(Guid.NewGuid(), T.Tenant, null, null, "x", MaintenancePriority.Low, false, a, T.Now).IsFailure);
        Assert.True(MaintenanceRequest.Create(Guid.NewGuid(), T.Tenant, null, "Lobi", "x", MaintenancePriority.Low, true, a, T.Now).IsFailure);
        Assert.True(MaintenanceRequest.Create(Guid.NewGuid(), T.Tenant, null, "Lobi", new string('a', 501), MaintenancePriority.Low, false, a, T.Now).IsFailure);
        var ok = MaintenanceRequest.Create(Guid.NewGuid(), T.Tenant, null, "Lobi", "Lamba", MaintenancePriority.High, false, a, T.Now).Value;
        Assert.True(ok.Resolve(a, T.Now).IsSuccess);
        Assert.True(ok.Resolve(a, T.Now).IsFailure);
        Assert.True(ok.Start(a, T.Now).IsFailure);
    }

    private static ServiceResource Spa(decimal rate = 60m) =>
        ServiceResource.Define(Guid.NewGuid(), T.Tenant, "SPA1", "SPA", "Spa", "EUR", rate, 10m, T.Audit(), T.Now).Value;

    [Fact]
    public void Booking_price_is_rate_times_duration_and_rules_hold()
    {
        var spa = Spa();
        var start = T.Now.AddHours(2);
        var b = ServiceBooking.Book(Guid.NewGuid(), spa, start, start.AddMinutes(90), null, T.Audit(), T.Now).Value;
        Assert.Equal(90m, b.Price.Amount);
        Assert.True(ServiceBooking.Book(Guid.NewGuid(), spa, start, start, null, T.Audit(), T.Now).IsFailure);
        Assert.True(ServiceBooking.Book(Guid.NewGuid(), spa, start, start.AddHours(13), null, T.Audit(), T.Now).IsFailure);
        Assert.True(ServiceBooking.Book(Guid.NewGuid(), spa, T.Now.AddHours(-1), T.Now.AddHours(1), null, T.Audit(), T.Now).IsFailure);
        Assert.True(ServiceBooking.Book(Guid.NewGuid(), Spa(0.01m), start, start.AddMinutes(1), null, T.Audit(), T.Now).IsFailure);
    }

    [Fact]
    public void Booking_transitions_respect_timing_and_are_terminal()
    {
        var spa = Spa();
        var start = T.Now.AddHours(2);
        var b = ServiceBooking.Book(Guid.NewGuid(), spa, start, start.AddHours(1), null, T.Audit(), T.Now).Value;
        Assert.True(b.Complete(T.Audit(), T.Now).IsFailure);
        Assert.True(b.MarkNoShow(T.Audit(), T.Now).IsFailure);
        Assert.True(b.Cancel(T.Audit(), start).IsFailure);
        Assert.True(b.Cancel(T.Audit(), T.Now).IsSuccess);
        Assert.True(b.Complete(T.Audit(), start.AddHours(2)).IsFailure);
    }
}
