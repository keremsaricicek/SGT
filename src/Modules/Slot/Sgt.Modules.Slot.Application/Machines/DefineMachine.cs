using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Machines;

public sealed record DefineMachineCommand(
    TenantId TenantId, string AssetNumber, string Location, string Brand, string Model, decimal Denomination, string Currency,
    decimal TheoreticalHoldPercent, AuditContext Audit);

/// <summary>Makine envanterine yeni makine ekler (varlık numarası tenant içinde benzersiz).</summary>
public sealed class DefineMachineHandler(ISlotMachineRepository machines, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DefineMachineCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineMachineCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var machine = SlotMachine.Define(
            Guid.NewGuid(), command.TenantId, command.AssetNumber, command.Location, command.Brand, command.Model, command.Denomination,
            command.Currency, command.TheoreticalHoldPercent);
        if (machine.IsFailure)
        {
            return machine.Error;
        }

        if (await machines.AssetExists(command.TenantId, machine.Value.AssetNumber, ct))
        {
            return SlotErrors.AssetNumberTaken;
        }

        machines.Add(machine.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "MachineDefined", machine.Value.AssetNumber, clock.UtcNow));
        await unitOfWork.Commit(ct);
        return machine.Value.Id;
    }
}
