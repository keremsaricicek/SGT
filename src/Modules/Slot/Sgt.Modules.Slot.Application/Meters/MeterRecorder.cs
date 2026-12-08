using Sgt.BuildingBlocks;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Meters;

/// <summary>Kaynaktan bağımsız tek okuma girdisi (elle, CSV, cihaz/SMIB).</summary>
public sealed record MeterReadingInput(
    string AssetNumber, DateTimeOffset ReadAt, SlotMeters Meters, ReadingMethod Method, string Reference, bool IsReset, string? Note);

/// <param name="WriteAudit">Okuma için ayrı denetim kaydı yazılsın mı (elle giriş evet; toplu/cihaz akışı özetle denetlenir).</param>
/// <param name="PublishToCasino">S Plus'a <see cref="SlotMetersReportedV1"/> yayınlansın mı.</param>
public sealed record RecordOptions(bool WriteAudit, bool PublishToCasino = true);

/// <summary>
/// Tüm sayaç girişlerinin (elle, CSV, SMIB) ortak yolu. Kabul edilen her okuma aynı olayı üretir:
/// <see cref="SlotMetersReportedV1"/> (Source "SSlot"); S Plus aynı tek sözleşmeden okur.
/// Geri giden sayaç reddedilir ve uyarı üretir; aynı referans ikinci kez gelirse yeni okuma oluşmaz.
/// </summary>
public sealed class MeterRecorder(
    ISlotMachineRepository machines, IMeterLedger ledger, MeterAlertRaiser alerts, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork)
{
    /// <summary>Olaydaki kaynak adı: S Slot ürününden gelen her okuma (elle, CSV, cihaz) bu kaynakla bildirilir.</summary>
    public const string EventSource = "SSlot";

    public async Task<Result> Record(TenantId tenantId, MeterReadingInput input, AuditContext audit, RecordOptions options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        var reference = input.Reference?.Trim() ?? string.Empty;
        if (reference.Length == 0)
        {
            return SlotErrors.ReferenceRequired;
        }

        if (reference.Length > SlotErrors.MaxReferenceLength)
        {
            return SlotErrors.ReferenceTooLong;
        }

        if (input.Note is { Length: > SlotErrors.MaxNoteLength })
        {
            return SlotErrors.NoteTooLong;
        }

        var machine = await machines.GetByAsset(tenantId, input.AssetNumber ?? string.Empty, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        if (await ledger.FindByReference(tenantId, reference, ct) is { } existing)
        {
            return IsSameRequest(existing, machine.Id, input) ? Result.Success() : SlotErrors.DuplicateRequestMismatch;
        }

        var previous = machine.LastMeters;
        var recorded = machine.Record(new MeterReading(Guid.NewGuid(), input.ReadAt, input.Meters, input.Method, reference, input.IsReset, input.Note, audit), alerts.UtcNow);
        if (recorded.IsFailure)
        {
            if (recorded.Error == SlotErrors.MeterWentBackwards)
            {
                await alerts.RaiseDecrease(tenantId, machine, previous ?? SlotMeters.Zero, input, ct);
            }

            return recorded.Error;
        }

        var reading = recorded.Value.Reading;
        ledger.Add(tenantId, recorded.Value);
        machines.Update(machine);
        if (options.PublishToCasino)
        {
            outbox.Add(new SlotMetersReportedV1(
                reading.Id, audit.CorrelationId, reading.ReadAt, tenantId, EventSource, reference, machine.AssetNumber, reading.ReadAt,
                reading.Meters.CoinIn, reading.Meters.CoinOut, reading.Meters.Jackpot, reading.Meters.GamesPlayed, reading.IsReset, reading.Note));
        }

        if (options.WriteAudit)
        {
            outbox.Add(SlotAuditEvents.Change(tenantId, audit, "ReadingEntered", $"{machine.AssetNumber} {reading.ReadAt:u}", reading.ReadAt));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }

    private static bool IsSameRequest(RecordedReading existing, Guid machineId, MeterReadingInput input) =>
        existing.MachineId == machineId && existing.Reading.ReadAt == input.ReadAt && existing.Reading.Meters == input.Meters
        && existing.Reading.IsReset == input.IsReset;
}

/// <summary>Anormal sayaç düşüşü uyarısı üretir ve kaydeder (reddedilen okuma kendisi kaydedilmez).</summary>
public sealed class MeterAlertRaiser(IAlertRepository alerts, ISlotUnitOfWork unitOfWork, IClock clock, ISlotOutbox? outbox = null)
{
    /// <summary>Okuma zaman penceresi (gelecek/çok eski) ve uyarı zaman damgası için tek saat kaynağı.</summary>
    public DateTimeOffset UtcNow => clock.UtcNow;

    public async Task RaiseDecrease(TenantId tenantId, SlotMachine machine, SlotMeters previous, MeterReadingInput attempted, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(attempted);
        var alert = MeterAlert.MeterDecreased(tenantId, machine.Id, machine.AssetNumber, previous, attempted.Meters, attempted.ReadAt, clock.UtcNow);
        if (await alerts.ExistsOpen(tenantId, machine.Id, alert.Kind, ct))
        {
            return;
        }

        alerts.Add(alert);
        outbox?.Add(new Notifications.Contracts.NotificationRequestedV1(
            Guid.NewGuid(), Guid.NewGuid(), clock.UtcNow, tenantId, Notifications.Contracts.NotificationKinds.MeterDecrease, "Warning", "Sayaç düşüşü",
            $"{machine.AssetNumber}: sayaç önceki okumadan küçük geldi.", null, "slot.alerts:view", $"alert:{alert.Id}"));
        await unitOfWork.Commit(ct);
    }
}
