using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Reservations;

/// <summary>
/// Müsaitlik kuralı (Spec 041 KK6): oda tipi başına kilit altında okunur ve en az bir boş oda aranır. Grup bloklarında (Spec 072) kesinti tarihi
/// geçmemiş ve henüz alınmamış odalar diğer satışlara kapalıdır; bloktan oda alırken o bloğun kendi payı sayılmaz (<paramref name="ownBlockId"/>).
/// </summary>
public sealed class AvailabilityGuard(IRoomRepository rooms, IReservationRepository reservations, IGroupBlockRepository? blocks = null, IClock? clock = null)
{
    public async Task<Result> Ensure(TenantId tenantId, Guid roomTypeId, DateOnly arrival, DateOnly departure, Guid? excludeReservationId, CancellationToken ct, Guid? ownBlockId = null, int roomCount = 1)
    {
        await reservations.LockRoomType(tenantId, roomTypeId, ct);
        var sellable = await rooms.CountSellable(tenantId, roomTypeId, ct);
        var stays = await reservations.ActiveStays(tenantId, roomTypeId, arrival, departure, excludeReservationId, ct);
        var held = blocks is null || clock is null ? 0 : await blocks.UnpickedRooms(tenantId, roomTypeId, arrival, departure, clock.LocalToday(), ownBlockId, ct);
        return Availability.MinFree(sellable, stays, arrival, departure) - held >= roomCount ? Result.Success() : HotelErrors.NoAvailability;
    }
}

/// <summary>ReservationId istemci idempotency anahtarıdır. Resepsiyon rezervasyonu doğrudan Onaylı açılır.</summary>
public sealed record CreateReservationCommand(
    TenantId TenantId, Guid ReservationId, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Adults, Guid? GuestId, AuditContext Audit, Guid? RatePlanId = null);

public sealed class CreateReservationHandler(
    IReservationRepository reservations, IRoomTypeRepository types, IGuestRepository guests, AvailabilityGuard guard, StayPricer pricer, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<CreateReservationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await reservations.Get(command.TenantId, command.ReservationId, ct) is { } existing)
        {
            return existing.Matches(command.RoomTypeId, command.Arrival, command.Departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null, command.RatePlanId)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var type = await types.Get(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (!type.Active)
        {
            return HotelErrors.RoomTypeInactive;
        }

        if (command.GuestId is { } guestId && await guests.Get(command.TenantId, guestId, ct) is null)
        {
            return HotelErrors.GuestNotFound;
        }

        var quote = await pricer.Quote(command.TenantId, type, command.RatePlanId, command.Arrival, command.Departure, ct);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        var reservation = Reservation.Request(
            command.ReservationId, command.TenantId, type, command.Arrival, command.Departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null,
            clock.LocalToday(), command.Audit, clock.UtcNow, quote.Value);
        if (reservation.IsFailure)
        {
            return reservation.Error;
        }

        var available = await guard.Ensure(command.TenantId, type.Id, command.Arrival, command.Departure, null, ct);
        if (available.IsFailure)
        {
            return available.Error;
        }

        reservations.Add(reservation.Value);
        await unitOfWork.Commit(ct);
        return reservation.Value.Id;
    }
}

public sealed record DecideReservationCommand(TenantId TenantId, Guid ReservationId, bool Approve, AuditContext Audit);

/// <summary>Talebi talebi açandan farklı bir kullanıcı onaylar/reddeder (Spec 041 KK5). Onayda müsaitlik yeniden okunur.</summary>
public sealed class DecideReservationHandler(IReservationRepository reservations, IGuestRepository guests, AvailabilityGuard guard, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<DecideReservationCommand>
{
    public async Task<Result> Handle(DecideReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Decision is { } decision)
        {
            var allowed = decision.CanDecide(command.Audit.Actor);
            if (allowed.IsFailure)
            {
                return allowed;
            }
        }

        if (command.Approve && reservation.Status == ReservationStatus.Requested)
        {
            var available = await guard.Ensure(command.TenantId, reservation.RoomTypeId, reservation.Arrival, reservation.Departure, reservation.Id, ct);
            if (available.IsFailure)
            {
                return available;
            }
        }

        var result = reservation.Decide(command.Approve, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        if (command.Approve && reservation.GuestId is null && reservation.PlayerId is { } player && await guests.FindByPlayer(command.TenantId, player, ct) is { } linked)
        {
            reservation.AttachGuestOnApproval(linked.Id);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record CancelReservationCommand(TenantId TenantId, Guid ReservationId, AuditContext Audit);

public sealed class CancelReservationHandler(IReservationRepository reservations, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<CancelReservationCommand>
{
    public async Task<Result> Handle(CancelReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Status == ReservationStatus.Cancelled)
        {
            return Result.Success();
        }

        var result = reservation.Cancel(command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record NoShowReservationCommand(TenantId TenantId, Guid ReservationId, AuditContext Audit);

public sealed class NoShowReservationHandler(IReservationRepository reservations, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<NoShowReservationCommand>
{
    public async Task<Result> Handle(NoShowReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Status == ReservationStatus.NoShow)
        {
            return Result.Success();
        }

        var result = reservation.MarkNoShow(clock.LocalToday(), command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record AssignGuestCommand(TenantId TenantId, Guid ReservationId, Guid GuestId, AuditContext Audit);

public sealed class AssignGuestHandler(IReservationRepository reservations, IGuestRepository guests, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<AssignGuestCommand>
{
    public async Task<Result> Handle(AssignGuestCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        var guest = await guests.Get(command.TenantId, command.GuestId, ct);
        if (guest is null)
        {
            return HotelErrors.GuestNotFound;
        }

        if (reservation.GuestId == guest.Id)
        {
            return Result.Success();
        }

        var result = reservation.AssignGuest(guest.Id, guest.PlayerId, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record CheckInCommand(TenantId TenantId, Guid ReservationId, Guid RoomId, AuditContext Audit);

/// <summary>Giriş (Spec 041 KK9). Aynı odaya tekrar istek etkisizdir.</summary>
public sealed class CheckInHandler(
    IReservationRepository reservations, IRoomRepository rooms, IClock clock, IHotelUnitOfWork unitOfWork, IFrontOfficeRepository? office = null, IFolioRepository? folios = null)
    : ICommandHandler<CheckInCommand>
{
    public async Task<Result> Handle(CheckInCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation is { Status: ReservationStatus.CheckedIn } && reservation.RoomId == command.RoomId)
        {
            return Result.Success();
        }

        var room = await rooms.Get(command.TenantId, command.RoomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        if (office is not null && folios is not null && await office.GetGuarantee(command.TenantId, reservation.Id, ct) is { Kind: GuaranteeKind.Deposit } guarantee)
        {
            // Garanti kuralı (Spec 068): depozito garantili rezervasyonda gereken depozito alınmadan giriş yapılmaz.
            var paid = (await folios.Get(command.TenantId, reservation.Id, ct))?.DepositTotal ?? 0m;
            if (!guarantee.IsSatisfiedBy(paid))
            {
                return HotelErrors.DepositRequired;
            }
        }

        var occupant = await reservations.OccupantOf(command.TenantId, room.Id, ct);
        var result = reservation.CheckIn(room, occupant is not null && occupant.Id != reservation.Id, clock.LocalToday(), command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetReservationQuery(TenantId TenantId, Guid ReservationId);

public sealed record ReservationView(
    Guid Id, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Nights, int Adults, string Currency, decimal NightlyRate, decimal TaxRatePercent, string Source, string Status,
    Guid? GuestId, Guid? PlayerId, Guid? RoomId, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset CreatedAt, DateTimeOffset? CheckedInAt, DateTimeOffset? CheckedOutAt,
    Guid? RatePlanId = null, decimal TotalAmount = 0m);

public static class ReservationViews
{
    public static ReservationView Of(Reservation r) =>
        new(
            r.Id, r.RoomTypeId, r.Arrival, r.Departure, r.Nights, r.Adults, r.Currency, r.NightlyRate.Amount, r.TaxRatePercent, r.Source.ToString(), r.Status.ToString(),
            r.GuestId, r.PlayerId, r.RoomId, r.RequestedBy.Value, r.Decision?.DecidedBy?.Value, r.CreatedAt, r.CheckedInAt, r.CheckedOutAt, r.RatePlanId, r.TotalAmount);
}

public sealed class GetReservationHandler(IReservationRepository reservations) : IQueryHandler<GetReservationQuery, ReservationView?>
{
    public async Task<ReservationView?> Handle(GetReservationQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await reservations.Get(query.TenantId, query.ReservationId, ct) is { } r ? ReservationViews.Of(r) : null;
    }
}

public sealed record ListReservationsQuery(TenantId TenantId, string? Status, Guid? RoomTypeId, DateOnly? ArrivalFrom, DateOnly? ArrivalTo, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take, Guid? PlayerId = null);

/// <summary>NextBeforeAt/NextBeforeId: sonraki sayfa için imleç; son sayfada null.</summary>
public sealed record ReservationPage(IReadOnlyList<ReservationView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListReservationsHandler(IReservationRepository reservations) : IQueryHandler<ListReservationsQuery, Result<ReservationPage>>
{
    private const int MaxTake = 100;

    public const int MaxRangeDays = 366;

    public async Task<Result<ReservationPage>> Handle(ListReservationsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ArrivalFrom is { } from && query.ArrivalTo is { } to && (to < from || to.DayNumber - from.DayNumber > MaxRangeDays))
        {
            return HotelErrors.InvalidRange;
        }

        var take = Math.Clamp(query.Take, 1, MaxTake);
        ReservationStatus? status = Enum.TryParse<ReservationStatus>(query.Status, true, out var s) ? s : null;
        var rows = await reservations.List(query.TenantId, new ReservationPageRequest(status, query.RoomTypeId, query.ArrivalFrom, query.ArrivalTo, query.BeforeAt, query.BeforeId, take, query.PlayerId), ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new ReservationPage(page.Select(ReservationViews.Of).ToList(), more ? page[^1].CreatedAt : null, more ? page[^1].Id : null);
    }
}

public sealed record AvailabilityQuery(TenantId TenantId, Guid RoomTypeId, DateOnly From, DateOnly To);

public sealed record AvailabilityView(Guid RoomTypeId, DateOnly From, DateOnly To, int SellableRooms, int MinFree);

public sealed class AvailabilityHandler(IRoomRepository rooms, IReservationRepository reservations, IGroupBlockRepository? blocks = null, IClock? clock = null)
    : IQueryHandler<AvailabilityQuery, Result<AvailabilityView>>
{
    public async Task<Result<AvailabilityView>> Handle(AvailabilityQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!Availability.IsValidRange(query.From, query.To, Reservation.MaxNights))
        {
            return HotelErrors.InvalidRange;
        }

        var to = query.To;
        var sellable = await rooms.CountSellable(query.TenantId, query.RoomTypeId, ct);
        var stays = await reservations.ActiveStays(query.TenantId, query.RoomTypeId, query.From, to, null, ct);
        var held = blocks is null || clock is null ? 0 : await blocks.UnpickedRooms(query.TenantId, query.RoomTypeId, query.From, to, clock.LocalToday(), null, ct);
        return new AvailabilityView(query.RoomTypeId, query.From, to, sellable, Availability.MinFree(sellable, stays, query.From, to) - held);
    }
}
