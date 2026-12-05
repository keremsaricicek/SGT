using Microsoft.EntityFrameworkCore;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Infrastructure.Persistence;

internal sealed partial class TrackedHotel
{
    public Dictionary<MaintenanceRequest, MaintenanceRow?> Maintenance { get; } = [];

    public Dictionary<ServiceResource, ServiceResourceRow?> Resources { get; } = [];

    public Dictionary<ServiceBooking, ServiceBookingRow?> Bookings { get; } = [];
}

internal sealed class MaintenanceRepository(HotelDbContext db, TrackedHotel tracked) : IMaintenanceRepository
{
    public async Task<MaintenanceRequest?> Get(TenantId tenantId, Guid requestId, CancellationToken ct)
    {
        if (tracked.Maintenance.Keys.SingleOrDefault(r => r.TenantId == tenantId && r.Id == requestId) is { } known)
        {
            return known;
        }

        var row = await db.Maintenance.SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == requestId, ct);
        if (row is null)
        {
            return null;
        }

        var request = ToDomain(row);
        tracked.Maintenance[request] = row;
        return request;
    }

    public void Add(MaintenanceRequest request) => tracked.Maintenance[request] = null;

    public Task<bool> HasOtherOpenOutOfOrder(TenantId tenantId, Guid roomId, Guid excludeId, CancellationToken ct)
    {
        var resolved = nameof(MaintenanceStatus.Resolved);
        return db.Maintenance.AnyAsync(r => r.TenantId == tenantId.Value && r.RoomId == roomId && r.OutOfOrder && r.Status != resolved && r.Id != excludeId, ct);
    }

    public async Task<IReadOnlyList<MaintenanceRequest>> List(TenantId tenantId, MaintenanceStatus? status, DateTimeOffset? beforeAt, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.Maintenance.AsNoTracking().Where(r => r.TenantId == tenantId.Value);
        if (status is { } s)
        {
            var name = s.ToString();
            query = query.Where(r => r.Status == name);
        }

        if (beforeAt is { } at && beforeId is { } id)
        {
            query = query.Where(r => r.CreatedAt < at || (r.CreatedAt == at && r.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static MaintenanceRequest ToDomain(MaintenanceRow r) => MaintenanceRequest.Restore(
        r.Id, new TenantId(r.TenantId), r.RoomId, r.AreaLabel, r.Description, Enum.Parse<MaintenancePriority>(r.Priority), r.OutOfOrder, Enum.Parse<MaintenanceStatus>(r.Status),
        new UserId(r.CreatedBy), r.CreatedAt, r.ResolvedAt);
}

internal sealed class ServiceResourceRepository(HotelDbContext db, TrackedHotel tracked) : IServiceResourceRepository
{
    public async Task<ServiceResource?> Get(TenantId tenantId, Guid resourceId, CancellationToken ct)
    {
        if (tracked.Resources.Keys.SingleOrDefault(r => r.TenantId == tenantId && r.Id == resourceId) is { } known)
        {
            return known;
        }

        var row = await db.ServiceResources.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == resourceId, ct);
        return row is null ? null : ToDomain(row);
    }

    public Task<bool> CodeExists(TenantId tenantId, string code, CancellationToken ct) => db.ServiceResources.AnyAsync(r => r.TenantId == tenantId.Value && r.Code == code, ct);

    public void Add(ServiceResource resource) => tracked.Resources[resource] = null;

    public async Task<IReadOnlyList<ServiceResource>> List(TenantId tenantId, CancellationToken ct) =>
        (await db.ServiceResources.AsNoTracking().Where(r => r.TenantId == tenantId.Value).OrderBy(r => r.Code).ToListAsync(ct)).Select(ToDomain).ToList();

    private static ServiceResource ToDomain(ServiceResourceRow r) =>
        ServiceResource.Restore(r.Id, new TenantId(r.TenantId), r.Code, r.Name, Enum.Parse<ServiceKind>(r.Kind), Money.Of(r.HourlyRate, r.Currency), r.TaxRatePercent);
}

internal sealed class ServiceBookingRepository(HotelDbContext db, TrackedHotel tracked) : IServiceBookingRepository
{
    public async Task<ServiceBooking?> Get(TenantId tenantId, Guid bookingId, CancellationToken ct)
    {
        if (tracked.Bookings.Keys.SingleOrDefault(b => b.TenantId == tenantId && b.Id == bookingId) is { } known)
        {
            return known;
        }

        var row = await db.ServiceBookings.SingleOrDefaultAsync(b => b.TenantId == tenantId.Value && b.Id == bookingId, ct);
        if (row is null)
        {
            return null;
        }

        var booking = ToDomain(row);
        tracked.Bookings[booking] = row;
        return booking;
    }

    public void Add(ServiceBooking booking) => tracked.Bookings[booking] = null;

    public async Task LockResource(TenantId tenantId, Guid resourceId, CancellationToken ct)
    {
        tracked.Transaction ??= await db.Database.BeginTransactionAsync(ct);
        var key = $"hotel.service:{tenantId.Value:N}:{resourceId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public Task<bool> Overlaps(TenantId tenantId, Guid resourceId, DateTimeOffset start, DateTimeOffset end, Guid? excludeId, CancellationToken ct)
    {
        var booked = nameof(BookingStatus.Booked);
        var completed = nameof(BookingStatus.Completed);
        return db.ServiceBookings.AnyAsync(
            b => b.TenantId == tenantId.Value && b.ResourceId == resourceId && (b.Status == booked || b.Status == completed) && b.StartAt < end && b.EndAt > start
                && (excludeId == null || b.Id != excludeId), ct);
    }

    public async Task<IReadOnlyList<ServiceBooking>> List(
        TenantId tenantId, Guid? resourceId, DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset? beforeStart, Guid? beforeId, int take, CancellationToken ct)
    {
        var query = db.ServiceBookings.AsNoTracking().Where(b => b.TenantId == tenantId.Value);
        if (resourceId is { } resource)
        {
            query = query.Where(b => b.ResourceId == resource);
        }

        if (from is { } f)
        {
            query = query.Where(b => b.StartAt >= f);
        }

        if (to is { } t)
        {
            query = query.Where(b => b.StartAt <= t);
        }

        if (beforeStart is { } at && beforeId is { } id)
        {
            query = query.Where(b => b.StartAt < at || (b.StartAt == at && b.Id.CompareTo(id) < 0));
        }

        return (await query.OrderByDescending(b => b.StartAt).ThenByDescending(b => b.Id).Take(take + 1).ToListAsync(ct)).Select(ToDomain).ToList();
    }

    private static ServiceBooking ToDomain(ServiceBookingRow r) => ServiceBooking.Restore(
        r.Id, new TenantId(r.TenantId), r.ResourceId, Enum.Parse<ServiceKind>(r.Kind), r.StartAt, r.EndAt, r.ReservationId, Money.Of(r.Price, r.Currency), r.TaxRatePercent,
        Enum.Parse<BookingStatus>(r.Status));
}

internal sealed partial class HotelUnitOfWork
{
    partial void SyncOperationsCore()
    {
        foreach (var (request, existing) in tracked.Maintenance.ToList())
        {
            var row = existing ?? db.Maintenance.Add(new MaintenanceRow
            {
                TenantId = request.TenantId.Value, Id = request.Id, RoomId = request.RoomId, AreaLabel = request.AreaLabel, Description = request.Description,
                Priority = request.Priority.ToString(), OutOfOrder = request.OutOfOrder, CreatedBy = request.CreatedBy.Value, CreatedAt = request.CreatedAt,
            }).Entity;
            tracked.Maintenance[request] = row;
            row.Status = request.Status.ToString();
            row.ResolvedAt = request.ResolvedAt;
            if (request.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(request.TenantId, "Maintenance", request.Id, request.PendingChanges);
            request.ClearPendingChanges();
        }

        foreach (var resource in tracked.Resources.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList())
        {
            db.ServiceResources.Add(new ServiceResourceRow
            {
                TenantId = resource.TenantId.Value, Id = resource.Id, Code = resource.Code, Name = resource.Name, Kind = resource.Kind.ToString(),
                Currency = resource.HourlyRate.Currency, HourlyRate = resource.HourlyRate.Amount, TaxRatePercent = resource.TaxRatePercent,
            });
            PublishChanges(resource.TenantId, "ServiceResource", resource.Id, resource.PendingChanges);
            resource.ClearPendingChanges();
        }

        tracked.Resources.Clear();

        foreach (var (booking, existing) in tracked.Bookings.ToList())
        {
            var first = booking.PendingChanges.Count > 0 ? booking.PendingChanges[0].Audit : null;
            var row = existing ?? db.ServiceBookings.Add(new ServiceBookingRow
            {
                TenantId = booking.TenantId.Value, Id = booking.Id, ResourceId = booking.ResourceId, Kind = booking.Kind.ToString(), StartAt = booking.Start, EndAt = booking.End,
                ReservationId = booking.ReservationId, Currency = booking.Price.Currency, Price = booking.Price.Amount, TaxRatePercent = booking.TaxRatePercent,
                CreatedBy = first?.Actor.Value ?? Guid.Empty,
            }).Entity;
            tracked.Bookings[booking] = row;
            row.Status = booking.Status.ToString();
            if (booking.PendingChanges.Count > 0)
            {
                row.Touch++;
            }

            PublishChanges(booking.TenantId, "ServiceBooking", booking.Id, booking.PendingChanges);
            booking.ClearPendingChanges();
        }
    }
}
