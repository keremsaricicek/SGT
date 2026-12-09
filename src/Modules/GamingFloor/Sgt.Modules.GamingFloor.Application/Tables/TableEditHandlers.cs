using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Tables;

/// <summary>Masa tanımı düzenleme (Spec 058). Kod ve para birimi değişmez.</summary>
public sealed record UpdateTableCommand(
    TenantId TenantId, Guid TableId, GameType GameType, decimal MinBet, decimal MaxBet, decimal HouseEdgePercent, int HandsPerHour, AuditContext Audit);

public sealed class UpdateTableHandler(ITableRepository tables, IFloorUnitOfWork unitOfWork, IClock clock) : ICommandHandler<UpdateTableCommand>
{
    public async Task<Result> Handle(UpdateTableCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var table = await tables.Get(command.TenantId, command.TableId, ct);
        if (table is null)
        {
            return FloorErrors.TableNotFound;
        }

        var result = table.Update(command.GameType, command.MinBet, command.MaxBet, command.HouseEdgePercent, command.HandsPerHour, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Masayı pasife alır (Active=false) veya etkinleştirir; tekrar istek etkisizdir.</summary>
public sealed record SetTableActiveCommand(TenantId TenantId, Guid TableId, bool Active, AuditContext Audit);

public sealed class SetTableActiveHandler(ITableRepository tables, IFloorUnitOfWork unitOfWork, IClock clock) : ICommandHandler<SetTableActiveCommand>
{
    public async Task<Result> Handle(SetTableActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var table = await tables.Get(command.TenantId, command.TableId, ct);
        if (table is null)
        {
            return FloorErrors.TableNotFound;
        }

        var result = command.Active ? table.Activate(command.Audit, clock.UtcNow) : table.Deactivate(command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
