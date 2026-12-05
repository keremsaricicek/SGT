using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Meters;

public sealed record EnterReadingCommand(
    TenantId TenantId, string AssetNumber, DateTimeOffset ReadAt, SlotMeters Meters, bool IsReset, string? Note, string Reference, AuditContext Audit);

/// <summary>Elle sayaç girişi; denetime düşer.</summary>
public sealed class EnterReadingHandler(MeterRecorder recorder) : ICommandHandler<EnterReadingCommand>
{
    public Task<Result> Handle(EnterReadingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return recorder.Record(
            command.TenantId,
            new MeterReadingInput(command.AssetNumber, command.ReadAt, command.Meters, ReadingMethod.Manual, command.Reference, command.IsReset, command.Note),
            command.Audit,
            new RecordOptions(WriteAudit: true),
            ct);
    }
}

public sealed record IngestDeviceReadingCommand(
    TenantId TenantId, string AssetNumber, DateTimeOffset ReadAt, SlotMeters Meters, bool IsReset, string? Note, string Reference, AuditContext Audit);

/// <summary>Cihazdan (SMIB / veri toplayıcı) gelen okuma. Hacim yüksek olduğundan okuma başına denetim kaydı yazılmaz; okuma kaydı zaten kalıcıdır.</summary>
public sealed class IngestDeviceReadingHandler(MeterRecorder recorder) : ICommandHandler<IngestDeviceReadingCommand>
{
    public Task<Result> Handle(IngestDeviceReadingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        return recorder.Record(
            command.TenantId,
            new MeterReadingInput(command.AssetNumber, command.ReadAt, command.Meters, ReadingMethod.Device, command.Reference, command.IsReset, command.Note),
            command.Audit,
            new RecordOptions(WriteAudit: false),
            ct);
    }
}
