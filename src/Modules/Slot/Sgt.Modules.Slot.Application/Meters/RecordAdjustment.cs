using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Meters;

public sealed record RecordAdjustmentCommand(
    TenantId TenantId, string AssetNumber, DateOnly BusinessDate, SlotMeters Delta, string Note, string Reference, AuditContext Audit);

/// <summary>
/// Sayaç düzeltmesi: okuma değiştirilmez; iş gününün rakamlarına eksi/artı fark eklenir (idempotency anahtarı zorunlu).
/// Aynı anahtar aynı içerikle tekrar gelirse sonuç aynıdır, farklıysa <see cref="SlotErrors.DuplicateRequestMismatch"/>.
/// </summary>
public sealed class RecordAdjustmentHandler(ISlotMachineRepository machines, IMeterLedger ledger, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordAdjustmentCommand>
{
    public async Task<Result> Handle(RecordAdjustmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var machine = await machines.GetByAsset(command.TenantId, command.AssetNumber ?? string.Empty, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        var adjustment = MeterAdjustment.Create(
            command.TenantId, machine.Id, command.BusinessDate, command.Delta, command.Note, command.Reference, command.Audit, clock.UtcNow);
        if (adjustment.IsFailure)
        {
            return adjustment.Error;
        }

        if (await ledger.FindAdjustment(command.TenantId, adjustment.Value.Reference, ct) is { } existing)
        {
            return existing.MachineId == machine.Id && existing.BusinessDate == command.BusinessDate && existing.Delta == command.Delta
                ? Result.Success()
                : SlotErrors.DuplicateRequestMismatch;
        }

        ledger.Add(adjustment.Value);
        outbox.Add(SlotAuditEvents.Change(
            command.TenantId, command.Audit, "MeterAdjusted", $"{machine.AssetNumber} {command.BusinessDate:yyyy-MM-dd}", adjustment.Value.At));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
