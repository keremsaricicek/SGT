using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Setup;

/// <summary>RoomTypeId istemci idempotency anahtarıdır.</summary>
public sealed record DefineRoomTypeCommand(
    TenantId TenantId, Guid RoomTypeId, string Code, string Name, int MaxOccupancy, string Currency, decimal NightlyRate, decimal TaxRatePercent, AuditContext Audit);

public sealed class DefineRoomTypeHandler(IRoomTypeRepository types, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefineRoomTypeCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineRoomTypeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await types.Get(command.TenantId, command.RoomTypeId, ct) is { } existing)
        {
            return string.Equals(existing.Code, (command.Code ?? string.Empty).Trim(), StringComparison.Ordinal) && existing.Name == (command.Name ?? string.Empty).Trim()
                && existing.MaxOccupancy == command.MaxOccupancy && string.Equals(existing.NightlyRate.Currency, (command.Currency ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
                && existing.NightlyRate.Amount == command.NightlyRate && existing.TaxRatePercent == command.TaxRatePercent
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var type = RoomType.Define(
            command.RoomTypeId, command.TenantId, command.Code, command.Name, command.MaxOccupancy, command.Currency, command.NightlyRate, command.TaxRatePercent, command.Audit, clock.UtcNow);
        if (type.IsFailure)
        {
            return type.Error;
        }

        if (await types.CodeExists(command.TenantId, type.Value.Code, ct))
        {
            return HotelErrors.CodeTaken;
        }

        types.Add(type.Value);
        await unitOfWork.Commit(ct);
        return type.Value.Id;
    }
}

public sealed record ListRoomTypesQuery(TenantId TenantId);

public sealed record RoomTypeView(Guid Id, string Code, string Name, int MaxOccupancy, string Currency, decimal NightlyRate, decimal TaxRatePercent, bool Active);

public sealed class ListRoomTypesHandler(IRoomTypeRepository types) : IQueryHandler<ListRoomTypesQuery, IReadOnlyList<RoomTypeView>>
{
    public async Task<IReadOnlyList<RoomTypeView>> Handle(ListRoomTypesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await types.List(query.TenantId, ct))
            .Select(t => new RoomTypeView(t.Id, t.Code, t.Name, t.MaxOccupancy, t.NightlyRate.Currency, t.NightlyRate.Amount, t.TaxRatePercent, t.Active)).ToList();
    }
}

/// <summary>RoomId istemci idempotency anahtarıdır.</summary>
public sealed record DefineRoomCommand(TenantId TenantId, Guid RoomId, string Number, int Floor, Guid RoomTypeId, AuditContext Audit);

public sealed class DefineRoomHandler(IRoomRepository rooms, IRoomTypeRepository types, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefineRoomCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineRoomCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await rooms.Get(command.TenantId, command.RoomId, ct) is { } existing)
        {
            return string.Equals(existing.Number, (command.Number ?? string.Empty).Trim(), StringComparison.Ordinal) && existing.Floor == command.Floor && existing.RoomTypeId == command.RoomTypeId
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var type = await types.Get(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        var room = Room.Define(command.RoomId, command.TenantId, command.Number, command.Floor, type, command.Audit, clock.UtcNow);
        if (room.IsFailure)
        {
            return room.Error;
        }

        if (await rooms.NumberExists(command.TenantId, room.Value.Number, ct))
        {
            return HotelErrors.CodeTaken;
        }

        rooms.Add(room.Value);
        await unitOfWork.Commit(ct);
        return room.Value.Id;
    }
}

public sealed record ListRoomsQuery(TenantId TenantId, Guid? RoomTypeId);

public sealed record RoomView(Guid Id, string Number, int Floor, Guid RoomTypeId, string Status, bool Active);

public sealed class ListRoomsHandler(IRoomRepository rooms) : IQueryHandler<ListRoomsQuery, IReadOnlyList<RoomView>>
{
    public async Task<IReadOnlyList<RoomView>> Handle(ListRoomsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await rooms.List(query.TenantId, query.RoomTypeId, ct)).Select(r => new RoomView(r.Id, r.Number, r.Floor, r.RoomTypeId, r.Status.ToString(), r.Active)).ToList();
    }
}
