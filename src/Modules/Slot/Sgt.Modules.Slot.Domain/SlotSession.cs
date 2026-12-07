using Sgt.BuildingBlocks;

namespace Sgt.Modules.Slot.Domain;

/// <summary>Oturum sonu özeti: sayaç farkları ve teorik kazanç (makine para biriminde).</summary>
public sealed record SessionResult(SlotMeters Delta, decimal TheoreticalWin);

/// <summary>
/// Slot oyuncu oturumu (kart tak/çıkar): başlangıç ve bitişteki makine sayaçlarının farkı oyuncunun oynadığı/kazandığıdır. Makinede ve oyuncuda
/// aynı anda en çok bir açık oturum. Bitiş yalnız bir kez; teorik kazanç = oynanan × teorik hold (aşağı yuvarlanır).
/// </summary>
public sealed class SlotSession
{
    private SlotSession(
        Guid id, TenantId tenantId, Guid playerId, Guid machineId, string assetNumber, string currency, decimal theoreticalHold, DateTimeOffset startedAt,
        SlotMeters startMeters, AuditContext startAudit, DateTimeOffset? endedAt, SlotMeters? endMeters, AuditContext? endAudit)
    {
        Id = id;
        TenantId = tenantId;
        PlayerId = playerId;
        MachineId = machineId;
        AssetNumber = assetNumber;
        Currency = currency;
        TheoreticalHold = theoreticalHold;
        StartedAt = startedAt;
        StartMeters = startMeters;
        StartAudit = startAudit;
        EndedAt = endedAt;
        EndMeters = endMeters;
        EndAudit = endAudit;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid PlayerId { get; }

    public Guid MachineId { get; }

    public string AssetNumber { get; }

    public string Currency { get; }

    public decimal TheoreticalHold { get; }

    public DateTimeOffset StartedAt { get; }

    public SlotMeters StartMeters { get; }

    public AuditContext StartAudit { get; }

    public DateTimeOffset? EndedAt { get; private set; }

    public SlotMeters? EndMeters { get; private set; }

    public AuditContext? EndAudit { get; private set; }

    public bool IsOpen => EndedAt is null;

    public SessionResult? Result => EndMeters is { } end ? Compute(end) : null;

    public static Result<SlotSession> Start(Guid id, SlotMachine machine, Guid playerId, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(audit);
        if (id == Guid.Empty || playerId == Guid.Empty)
        {
            return SlotErrors.SessionNotFound;
        }

        return machine.LastMeters is not { } meters
            ? SlotErrors.NoMeterForCount
            : new SlotSession(id, machine.TenantId, playerId, machine.Id, machine.AssetNumber, machine.Currency, machine.TheoreticalHoldPercent, now, meters, audit, null, null, null);
    }

    public static SlotSession Restore(
        Guid id, TenantId tenantId, Guid playerId, Guid machineId, string assetNumber, string currency, decimal theoreticalHold, DateTimeOffset startedAt,
        SlotMeters startMeters, AuditContext startAudit, DateTimeOffset? endedAt, SlotMeters? endMeters, AuditContext? endAudit) =>
        new(id, tenantId, playerId, machineId, assetNumber, currency, theoreticalHold, startedAt, startMeters, startAudit, endedAt, endMeters, endAudit);

    public Result<SessionResult> End(SlotMachine machine, AuditContext audit, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(audit);
        if (!IsOpen)
        {
            return SlotErrors.SessionAlreadyEnded;
        }

        var end = machine.LastMeters ?? StartMeters;
        if (end.AnyBelow(StartMeters))
        {
            return SlotErrors.SessionMeterWentBackwards;
        }

        EndedAt = now;
        EndMeters = end;
        EndAudit = audit;
        return Compute(end);
    }

    private SessionResult Compute(SlotMeters end)
    {
        var delta = end.Minus(StartMeters);
        return new SessionResult(delta, decimal.Round(delta.CoinIn * TheoreticalHold / 100m, 2, MidpointRounding.ToZero));
    }
}
