using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.FrontOffice;

/// <summary>ReservationId idempotency anahtarıdır. Walk-in: bugün gelen, rezervasyonsuz misafir; oda seçilir, rezervasyon açılır ve giriş aynı işlemde yapılır.</summary>
public sealed record WalkInCommand(TenantId TenantId, Guid ReservationId, Guid RoomId, Guid GuestId, int Nights, int Adults, Guid? RatePlanId, AuditContext Audit);

public sealed class WalkInHandler(
    IReservationRepository reservations, IRoomRepository rooms, IRoomTypeRepository types, IGuestRepository guests, AvailabilityGuard guard, StayPricer pricer, IClock clock,
    IHotelUnitOfWork unitOfWork)
    : ICommandHandler<WalkInCommand, Guid>
{
    public async Task<Result<Guid>> Handle(WalkInCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var room = await rooms.Get(command.TenantId, command.RoomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        if (await reservations.Get(command.TenantId, command.ReservationId, ct) is { } existing)
        {
            return existing.Status == ReservationStatus.CheckedIn && existing.RoomId == room.Id && existing.GuestId == command.GuestId && existing.Adults == command.Adults
                && existing.Nights == command.Nights && existing.Source == ReservationSource.FrontDesk && existing.RatePlanId == command.RatePlanId
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (command.Nights is < 1 or > Reservation.MaxNights)
        {
            return HotelErrors.WalkInInvalid;
        }

        if (await guests.Get(command.TenantId, command.GuestId, ct) is null)
        {
            return HotelErrors.GuestNotFound;
        }

        var type = await types.Get(command.TenantId, room.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (!type.Active)
        {
            return HotelErrors.RoomTypeInactive;
        }

        var today = clock.LocalToday();
        var departure = today.AddDays(command.Nights);
        var quote = await pricer.Quote(command.TenantId, type, command.RatePlanId, today, departure, ct);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        var now = clock.UtcNow;
        var created = Reservation.Request(command.ReservationId, command.TenantId, type, today, departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null, today, command.Audit, now, quote.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var available = await guard.Ensure(command.TenantId, type.Id, today, departure, null, ct);
        if (available.IsFailure)
        {
            return available.Error;
        }

        var occupant = await reservations.OccupantOf(command.TenantId, room.Id, ct);
        var checkedIn = created.Value.CheckIn(room, occupant is not null, today, command.Audit, now);
        if (checkedIn.IsFailure)
        {
            return checkedIn.Error;
        }

        reservations.Add(created.Value);
        await unitOfWork.Commit(ct);
        return created.Value.Id;
    }
}

/// <summary>
/// Oda değişimi / upgrade (Spec 069). Upgrade=false: aynı tip başka oda; true: farklı tipe geçiş. ExtraCharge &gt; 0 ise ücret farkı folioya "Diğer" masrafı olarak yazılır
/// (ExtraChargeEntryId zorunlu, idempotency anahtarı). Eski oda Dirty olur. Aynı hedef odaya tekrar istek etkisizdir.
/// </summary>
public sealed record MoveRoomCommand(TenantId TenantId, Guid ReservationId, Guid ToRoomId, bool Upgrade, decimal ExtraCharge, Guid? ExtraChargeEntryId, AuditContext Audit);

public sealed class MoveRoomHandler(
    IReservationRepository reservations, IRoomRepository rooms, FolioAccess access, ITaxSettingsRepository tax, IClock clock, IHotelUnitOfWork unitOfWork, StayKeyReplacer? keyReplacer = null) : ICommandHandler<MoveRoomCommand>
{
    public async Task<Result> Handle(MoveRoomCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Status == ReservationStatus.CheckedIn && reservation.RoomId == command.ToRoomId)
        {
            return Result.Success();
        }

        if (command.ExtraCharge < 0 || (command.ExtraCharge > 0 && (command.ExtraChargeEntryId is null || !HotelRules.IsAmount(command.ExtraCharge))))
        {
            return HotelErrors.InvalidAmount;
        }

        var target = await rooms.Get(command.TenantId, command.ToRoomId, ct);
        if (target is null)
        {
            return HotelErrors.RoomNotFound;
        }

        if (reservation.Status != ReservationStatus.CheckedIn || reservation.RoomId is not { } fromId)
        {
            return HotelErrors.RoomMoveInvalid;
        }

        var from = await rooms.Get(command.TenantId, fromId, ct);
        var occupant = await reservations.OccupantOf(command.TenantId, target.Id, ct);
        var now = clock.UtcNow;
        var moved = reservation.MoveRoom(target, from?.Number ?? fromId.ToString(), occupant is not null, command.Upgrade, command.Audit, now);
        if (moved.IsFailure)
        {
            return moved;
        }

        from?.MarkDirty(command.Audit, now);
        if (command.ExtraCharge > 0)
        {
            var folio = await access.GetOrOpen(command.TenantId, reservation, command.Audit, ct);
            var posted = folio.PostCharge(
                command.ExtraChargeEntryId!.Value, FolioEntryKind.Other, Money.Of(command.ExtraCharge, folio.Currency), await tax.CurrentDefault(command.TenantId, ct),
                command.Upgrade ? "Upgrade farkı" : "Oda değişimi farkı", null, null, null, null, command.Audit, now);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        // Cihazda kart basma en sona bırakılır: doğrulama ve ek ücret başarılı olmadan fiziksel kart üretilmez; commit düşerse geri alınır.
        var newCard = keyReplacer is null ? null : await keyReplacer.Replace(command.TenantId, reservation, fromId, target.Number, command.Audit, now, ct);
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch
        {
            await keyReplacer!.Undo(command.TenantId, newCard, CancellationToken.None);
            throw;
        }

        return Result.Success();
    }
}

/// <summary>
/// Erken/geç çıkış ücreti (Spec 069). Type: Early (çıkış gününden önce) veya Late (çıkış günü ya da sonrası). Tutar brüt, tesis varsayılan vergisiyle folioya "Diğer" masrafı olur.
/// Erken çıkışta kullanılmayan geceler çıkış işleminde zaten yazılmaz (gece ücreti yalnız geçen geceler için). EntryId idempotency anahtarıdır.
/// </summary>
public sealed record PostDepartureFeeCommand(TenantId TenantId, Guid ReservationId, Guid EntryId, string Type, decimal Amount, AuditContext Audit);

public sealed class PostDepartureFeeHandler(IReservationRepository reservations, FolioAccess access, ITaxSettingsRepository tax, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<PostDepartureFeeCommand, Guid>
{
    public async Task<Result<Guid>> Handle(PostDepartureFeeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        var early = string.Equals(command.Type, "Early", StringComparison.OrdinalIgnoreCase);
        var late = string.Equals(command.Type, "Late", StringComparison.OrdinalIgnoreCase);
        if (!early && !late)
        {
            return HotelErrors.DepartureFeeInvalid;
        }

        var description = early ? "Erken çıkış ücreti" : "Geç çıkış ücreti";
        var folio = await access.GetOrOpen(command.TenantId, reservation, command.Audit, ct);
        if (folio.FindEntry(command.EntryId) is { } existing)
        {
            return existing.Kind == FolioEntryKind.Other && existing.Amount.Amount == command.Amount && existing.Description == description && !existing.IsReversal
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (reservation.Status != ReservationStatus.CheckedIn)
        {
            return HotelErrors.StayNotInHouse;
        }

        var today = clock.LocalToday();
        if ((early && today >= reservation.Departure) || (late && today < reservation.Departure))
        {
            return HotelErrors.DepartureFeeInvalid;
        }

        var posted = folio.PostCharge(
            command.EntryId, FolioEntryKind.Other, Money.Of(command.Amount, folio.Currency), await tax.CurrentDefault(command.TenantId, ct), description, null, null, null, null, command.Audit, clock.UtcNow);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        await unitOfWork.Commit(ct);
        return posted.Value.Id;
    }
}
