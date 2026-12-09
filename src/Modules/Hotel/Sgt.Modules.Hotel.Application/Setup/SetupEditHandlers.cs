using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Setup;

/// <summary>Oda tipi düzenleme (Spec 063): yalnız ad ve azami kişi. Kod/para birimi/fiyat/vergi değişmez; fiyat değişikliği fiyat planıyla yapılır.</summary>
public sealed record UpdateRoomTypeCommand(TenantId TenantId, Guid RoomTypeId, string Name, int MaxOccupancy, AuditContext Audit);

public sealed class UpdateRoomTypeHandler(IRoomTypeRepository types, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<UpdateRoomTypeCommand>
{
    public async Task<Result> Handle(UpdateRoomTypeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var type = await types.GetForUpdate(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        var result = type.Update(command.Name, command.MaxOccupancy, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record SetRoomTypeActiveCommand(TenantId TenantId, Guid RoomTypeId, bool Active, AuditContext Audit);

/// <summary>
/// Pasife alma: oda tipi kilidi altında, tipte aktif oda ve bugünden sonra biten bekleyen/onaylı/giriş yapmış rezervasyon yoksa. Tekrar istek etkisizdir.
/// </summary>
public sealed class SetRoomTypeActiveHandler(IRoomTypeRepository types, IRoomRepository rooms, IReservationRepository reservations, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<SetRoomTypeActiveCommand>
{
    public async Task<Result> Handle(SetRoomTypeActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var type = await types.GetForUpdate(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (command.Active)
        {
            type.Activate(command.Audit, clock.UtcNow);
        }
        else
        {
            await reservations.LockRoomType(command.TenantId, type.Id, ct);
            if ((await rooms.List(command.TenantId, type.Id, ct)).Any(r => r.Active) || await reservations.HasOpenStays(command.TenantId, type.Id, clock.LocalToday(), ct))
            {
                return HotelErrors.RoomTypeInUse;
            }

            type.Deactivate(command.Audit, clock.UtcNow);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record UpdateRoomCommand(TenantId TenantId, Guid RoomId, string Number, int Floor, AuditContext Audit);

public sealed class UpdateRoomHandler(IRoomRepository rooms, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<UpdateRoomCommand>
{
    public async Task<Result> Handle(UpdateRoomCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var room = await rooms.Get(command.TenantId, command.RoomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        var result = room.Update(command.Number, command.Floor, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        if (room.PendingChanges.Count > 0 && await rooms.NumberTaken(command.TenantId, room.Number, room.Id, ct))
        {
            return HotelErrors.CodeTaken;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record SetRoomActiveCommand(TenantId TenantId, Guid RoomId, bool Active, AuditContext Audit);

/// <summary>Dolu (giriş yapmış konaklaması olan) oda pasife alınamaz. Pasif oda satılmaz ve girişe uygun değildir.</summary>
public sealed class SetRoomActiveHandler(IRoomRepository rooms, IReservationRepository reservations, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<SetRoomActiveCommand>
{
    public async Task<Result> Handle(SetRoomActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var room = await rooms.Get(command.TenantId, command.RoomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        if (command.Active)
        {
            room.Activate(command.Audit, clock.UtcNow);
        }
        else
        {
            if (await reservations.OccupantOf(command.TenantId, room.Id, ct) is not null)
            {
                return HotelErrors.RoomInUse;
            }

            room.Deactivate(command.Audit, clock.UtcNow);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
