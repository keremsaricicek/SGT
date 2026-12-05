using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Operations;

public enum HousekeepingAction
{
    Start,
    Finish,
    Inspect,
}

/// <summary>Oda temizlik adımı (Spec 043 KK1). Aynı kullanıcının aynı adımı tekrarı etkisizdir.</summary>
public sealed record HousekeepingCommand(TenantId TenantId, Guid RoomId, HousekeepingAction Action, AuditContext Audit);

public sealed class HousekeepingHandler(IRoomRepository rooms, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<HousekeepingCommand>
{
    public async Task<Result> Handle(HousekeepingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var room = await rooms.Get(command.TenantId, command.RoomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        var target = command.Action switch
        {
            HousekeepingAction.Start => HousekeepingStatus.Cleaning,
            HousekeepingAction.Finish => HousekeepingStatus.Clean,
            _ => HousekeepingStatus.Inspected,
        };
        if (room.Status == target && room.StatusBy == command.Audit.Actor)
        {
            return Result.Success();
        }

        var now = clock.UtcNow;
        var result = command.Action switch
        {
            HousekeepingAction.Start => room.StartCleaning(command.Audit, now),
            HousekeepingAction.Finish => room.FinishCleaning(command.Audit, now),
            _ => room.Inspect(command.Audit, now),
        };
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>RequestId idempotency anahtarı. Priority: Low, Normal, High, Urgent. OutOfOrder için oda zorunlu.</summary>
public sealed record CreateMaintenanceCommand(
    TenantId TenantId, Guid RequestId, Guid? RoomId, string? AreaLabel, string Description, string Priority, bool OutOfOrder, AuditContext Audit);

public sealed class CreateMaintenanceHandler(IMaintenanceRepository requests, IRoomRepository rooms, IReservationRepository reservations, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<CreateMaintenanceCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateMaintenanceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await requests.Get(command.TenantId, command.RequestId, ct) is { } existing)
        {
            return existing.RoomId == command.RoomId && existing.OutOfOrder == command.OutOfOrder && existing.Description == (command.Description ?? string.Empty).Trim()
                && string.Equals(existing.Priority.ToString(), command.Priority, StringComparison.OrdinalIgnoreCase)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (!Enum.TryParse<MaintenancePriority>(command.Priority, true, out var priority))
        {
            return HotelErrors.MaintenanceInvalid;
        }

        var request = MaintenanceRequest.Create(
            command.RequestId, command.TenantId, command.RoomId, command.AreaLabel, command.Description, priority, command.OutOfOrder, command.Audit, clock.UtcNow);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (command.RoomId is { } roomId)
        {
            var room = await rooms.Get(command.TenantId, roomId, ct);
            if (room is null)
            {
                return HotelErrors.RoomNotFound;
            }

            if (command.OutOfOrder)
            {
                if (await reservations.OccupantOf(command.TenantId, roomId, ct) is not null)
                {
                    return HotelErrors.RoomInUse;
                }

                room.TakeOutOfOrder($"{room.Number} bakım", command.Audit, clock.UtcNow);
            }
        }

        requests.Add(request.Value);
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public enum MaintenanceAction
{
    Start,
    Resolve,
}

public sealed record UpdateMaintenanceCommand(TenantId TenantId, Guid RequestId, MaintenanceAction Action, AuditContext Audit);

public sealed class UpdateMaintenanceHandler(IMaintenanceRepository requests, IRoomRepository rooms, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<UpdateMaintenanceCommand>
{
    public async Task<Result> Handle(UpdateMaintenanceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await requests.Get(command.TenantId, command.RequestId, ct);
        if (request is null)
        {
            return HotelErrors.MaintenanceNotFound;
        }

        var now = clock.UtcNow;
        if (command.Action == MaintenanceAction.Start)
        {
            if (request.Status == MaintenanceStatus.InProgress)
            {
                return Result.Success();
            }

            var started = request.Start(command.Audit, now);
            if (started.IsFailure)
            {
                return started;
            }
        }
        else
        {
            if (request.Status == MaintenanceStatus.Resolved)
            {
                return Result.Success();
            }

            var resolved = request.Resolve(command.Audit, now);
            if (resolved.IsFailure)
            {
                return resolved;
            }

            if (request.OutOfOrder && request.RoomId is { } roomId && !await requests.HasOtherOpenOutOfOrder(command.TenantId, roomId, request.Id, ct))
            {
                (await rooms.Get(command.TenantId, roomId, ct))?.ReturnToService($"bakım {request.Id}", command.Audit, now);
            }
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record MaintenanceView(
    Guid Id, Guid? RoomId, string? AreaLabel, string Description, string Priority, bool OutOfOrder, string Status, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt);

public sealed record MaintenancePage(IReadOnlyList<MaintenanceView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed record ListMaintenanceQuery(TenantId TenantId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed class ListMaintenanceHandler(IMaintenanceRepository requests) : IQueryHandler<ListMaintenanceQuery, MaintenancePage>
{
    public async Task<MaintenancePage> Handle(ListMaintenanceQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, 100);
        MaintenanceStatus? status = Enum.TryParse<MaintenanceStatus>(query.Status, true, out var s) ? s : null;
        var rows = await requests.List(query.TenantId, status, query.BeforeAt, query.BeforeId, take, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new MaintenancePage(
            page.Select(r => new MaintenanceView(r.Id, r.RoomId, r.AreaLabel, r.Description, r.Priority.ToString(), r.OutOfOrder, r.Status.ToString(), r.CreatedAt, r.ResolvedAt)).ToList(),
            more ? page[^1].CreatedAt : null, more ? page[^1].Id : null);
    }
}

/// <summary>ResourceId idempotency anahtarı. Kind: Spa, MeetingRoom. Saatlik fiyat KDV dahil.</summary>
public sealed record DefineServiceResourceCommand(
    TenantId TenantId, Guid ResourceId, string Code, string Name, string Kind, string Currency, decimal HourlyRate, decimal TaxRatePercent, AuditContext Audit);

public sealed class DefineServiceResourceHandler(IServiceResourceRepository resources, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefineServiceResourceCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineServiceResourceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await resources.Get(command.TenantId, command.ResourceId, ct) is { } existing)
        {
            return string.Equals(existing.Code, (command.Code ?? string.Empty).Trim(), StringComparison.Ordinal) && existing.Name == (command.Name ?? string.Empty).Trim()
                && string.Equals(existing.Kind.ToString(), command.Kind, StringComparison.OrdinalIgnoreCase)
                && string.Equals(existing.HourlyRate.Currency, (command.Currency ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
                && existing.HourlyRate.Amount == command.HourlyRate && existing.TaxRatePercent == command.TaxRatePercent
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var resource = ServiceResource.Define(
            command.ResourceId, command.TenantId, command.Code, command.Name, command.Kind, command.Currency, command.HourlyRate, command.TaxRatePercent, command.Audit, clock.UtcNow);
        if (resource.IsFailure)
        {
            return resource.Error;
        }

        if (await resources.CodeExists(command.TenantId, resource.Value.Code, ct))
        {
            return HotelErrors.CodeTaken;
        }

        resources.Add(resource.Value);
        await unitOfWork.Commit(ct);
        return resource.Value.Id;
    }
}

public sealed record ServiceResourceView(Guid Id, string Code, string Name, string Kind, string Currency, decimal HourlyRate, decimal TaxRatePercent);

public sealed record ListServiceResourcesQuery(TenantId TenantId);

public sealed class ListServiceResourcesHandler(IServiceResourceRepository resources) : IQueryHandler<ListServiceResourcesQuery, IReadOnlyList<ServiceResourceView>>
{
    public async Task<IReadOnlyList<ServiceResourceView>> Handle(ListServiceResourcesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await resources.List(query.TenantId, ct))
            .Select(r => new ServiceResourceView(r.Id, r.Code, r.Name, r.Kind.ToString(), r.HourlyRate.Currency, r.HourlyRate.Amount, r.TaxRatePercent)).ToList();
    }
}

/// <summary>BookingId idempotency anahtarı. ReservationId verilirse tamamlanınca folioya yazılır.</summary>
public sealed record BookServiceCommand(TenantId TenantId, Guid BookingId, Guid ResourceId, DateTimeOffset Start, DateTimeOffset End, Guid? ReservationId, AuditContext Audit);

public static class OperationPermissions
{
    public const string FolioPost = "hotel.folios:post";
}

public sealed class BookServiceHandler(
    IServiceResourceRepository resources, IServiceBookingRepository bookings, IReservationRepository reservations, IPermissionChecker permissions, IClock clock,
    IHotelUnitOfWork unitOfWork) : ICommandHandler<BookServiceCommand, Guid>
{
    public async Task<Result<Guid>> Handle(BookServiceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await bookings.Get(command.TenantId, command.BookingId, ct) is { } existing)
        {
            return existing.ResourceId == command.ResourceId && existing.Start == ServiceBooking.Normalize(command.Start) && existing.End == ServiceBooking.Normalize(command.End) && existing.ReservationId == command.ReservationId
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var resource = await resources.Get(command.TenantId, command.ResourceId, ct);
        if (resource is null)
        {
            return HotelErrors.ResourceNotFound;
        }

        var booking = ServiceBooking.Book(command.BookingId, resource, command.Start, command.End, command.ReservationId, command.Audit, clock.UtcNow);
        if (booking.IsFailure)
        {
            return booking.Error;
        }

        if (command.ReservationId is { } reservationId)
        {
            // Folioya ücret yazacak rezervasyon yalnız folio yetkisi olanca bağlanır (Spec 043 güvenlik).
            if (!await permissions.HasPermission(command.TenantId, command.Audit.Actor, OperationPermissions.FolioPost, ct))
            {
                return HotelErrors.FolioPermissionRequired;
            }

            var reservation = await reservations.Get(command.TenantId, reservationId, ct);
            if (reservation is null)
            {
                return HotelErrors.ReservationNotFound;
            }

            if (reservation.Status is not (ReservationStatus.Approved or ReservationStatus.CheckedIn))
            {
                return HotelErrors.InvalidStatus;
            }
        }

        await bookings.LockResource(command.TenantId, command.ResourceId, ct);
        if (await bookings.Overlaps(command.TenantId, command.ResourceId, booking.Value.Start, booking.Value.End, null, ct))
        {
            return HotelErrors.BookingOverlap;
        }

        bookings.Add(booking.Value);
        await unitOfWork.Commit(ct);
        return booking.Value.Id;
    }
}

public enum BookingAction
{
    Complete,
    Cancel,
    NoShow,
}

/// <summary>Complete: bağlı otel rezervasyonu varsa fiyat folioya yazılır (anahtar rezervasyon-hizmet kimliği); tekrar istek etkisizdir.</summary>
public sealed record BookingTransitionCommand(TenantId TenantId, Guid BookingId, BookingAction Action, AuditContext Audit);

public sealed class BookingTransitionHandler(
    IServiceBookingRepository bookings, IServiceResourceRepository resources, IReservationRepository reservations, FolioAccess access, CurrencyConverter converter,
    IPermissionChecker permissions, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<BookingTransitionCommand>
{
    public async Task<Result> Handle(BookingTransitionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var booking = await bookings.Get(command.TenantId, command.BookingId, ct);
        if (booking is null)
        {
            return HotelErrors.BookingNotFound;
        }

        var already = command.Action switch
        {
            BookingAction.Complete => BookingStatus.Completed,
            BookingAction.Cancel => BookingStatus.Cancelled,
            _ => BookingStatus.NoShow,
        };
        if (booking.Status == already)
        {
            return Result.Success();
        }

        var now = clock.UtcNow;
        Result moved;
        switch (command.Action)
        {
            case BookingAction.Complete:
                if (booking.ReservationId is not null && !await permissions.HasPermission(command.TenantId, command.Audit.Actor, OperationPermissions.FolioPost, ct))
                {
                    return HotelErrors.FolioPermissionRequired;
                }

                moved = booking.Complete(command.Audit, now);
                if (moved.IsFailure)
                {
                    return moved;
                }

                var posted = await Post(command, booking, now, ct);
                if (posted.IsFailure)
                {
                    return posted;
                }

                break;
            case BookingAction.Cancel:
                moved = booking.Cancel(command.Audit, now);
                break;
            default:
                moved = booking.MarkNoShow(command.Audit, now);
                break;
        }

        if (moved.IsFailure)
        {
            return moved;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }

    private async Task<Result> Post(BookingTransitionCommand command, ServiceBooking booking, DateTimeOffset now, CancellationToken ct)
    {
        if (booking.ReservationId is not { } reservationId)
        {
            return Result.Success();
        }

        var reservation = await reservations.Get(command.TenantId, reservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Status != ReservationStatus.CheckedIn)
        {
            return HotelErrors.StayNotInHouse;
        }

        var resource = await resources.Get(command.TenantId, booking.ResourceId, ct);
        var folio = await access.GetOrOpen(command.TenantId, reservation, command.Audit, ct);
        var converted = await converter.ToFolio(command.TenantId, booking.Price, folio.Currency, ct);
        if (converted.IsFailure)
        {
            return converted.Error;
        }

        var kind = booking.Kind == ServiceKind.Spa ? FolioEntryKind.Spa : FolioEntryKind.MeetingRoom;
        var description = $"{(booking.Kind == ServiceKind.Spa ? "SPA" : "Toplantı salonu")} {resource?.Code}";
        var entry = folio.PostCharge(
            booking.Id, kind, converted.Value.Folio, booking.TaxRatePercent, description, null, booking.Id, converted.Value.Original, converted.Value.Rate, command.Audit, now);
        return entry.IsFailure ? entry.Error : Result.Success();
    }
}

public sealed record ServiceBookingView(Guid Id, Guid ResourceId, string Kind, DateTimeOffset Start, DateTimeOffset End, Guid? ReservationId, string Currency, decimal Price, string Status);

public sealed record ServiceBookingPage(IReadOnlyList<ServiceBookingView> Items, DateTimeOffset? NextBeforeStart, Guid? NextBeforeId);

public sealed record ListServiceBookingsQuery(TenantId TenantId, Guid? ResourceId, DateTimeOffset? From, DateTimeOffset? To, DateTimeOffset? BeforeStart, Guid? BeforeId, int Take);

public sealed class ListServiceBookingsHandler(IServiceBookingRepository bookings) : IQueryHandler<ListServiceBookingsQuery, Result<ServiceBookingPage>>
{
    public async Task<Result<ServiceBookingPage>> Handle(ListServiceBookingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.From is { } from && query.To is { } to && (to < from || to - from > TimeSpan.FromDays(366)))
        {
            return HotelErrors.InvalidRange;
        }

        var take = Math.Clamp(query.Take, 1, 100);
        var rows = await bookings.List(query.TenantId, query.ResourceId, query.From, query.To, query.BeforeStart, query.BeforeId, take, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new ServiceBookingPage(
            page.Select(b => new ServiceBookingView(b.Id, b.ResourceId, b.Kind.ToString(), b.Start, b.End, b.ReservationId, b.Price.Currency, b.Price.Amount, b.Status.ToString())).ToList(),
            more ? page[^1].Start : null, more ? page[^1].Id : null);
    }
}
