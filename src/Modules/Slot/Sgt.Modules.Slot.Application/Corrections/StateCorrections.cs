using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Corrections;

/// <summary>Düzeltme akışının ortak okumaları: tek saat kaynağı ve defterdeki en son okuma zamanı.</summary>
public sealed class CorrectionGuard(IMeterLedger ledger, IClock clock)
{
    public DateTimeOffset UtcNow => clock.UtcNow;

    public async Task<DateTimeOffset?> LatestReadingAt(TenantId tenantId, Guid machineId, CancellationToken ct)
    {
        var latest = await ledger.Latest(tenantId, machineId, 1, ct);
        return latest.Count == 0 ? null : latest[0].Reading.ReadAt;
    }
}

/// <param name="SupersedesReadings">Yeni son okuma zamanı kayıtlı okumalardan eskiyse true verilmelidir (kayıtları açıkça geçersiz sayar).</param>
public sealed record RequestStateCorrectionCommand(
    TenantId TenantId, string AssetNumber, DateTimeOffset NewLastReadAt, SlotMeters NewMeters, string Note, string Reference, AuditContext Audit,
    bool SupersedesReadings = false);

/// <summary>
/// Supervisor makinenin son okuma durumunun düzeltilmesini ister (ör. ileri tarihli hatalı okuma sonrası). Dört göz: ikinci kişi onaylar.
/// İstek anındaki makine durumu saklanır, istek 24 saat geçerlidir. Aynı referans aynı içerikle tekrar gelirse mevcut isteğin kimliği döner.
/// </summary>
public sealed class RequestStateCorrectionHandler(
    ISlotMachineRepository machines, IStateCorrectionRepository corrections, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, CorrectionGuard guard)
    : ICommandHandler<RequestStateCorrectionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestStateCorrectionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var machine = await machines.GetByAsset(command.TenantId, command.AssetNumber ?? string.Empty, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        var now = guard.UtcNow;
        var request = StateCorrection.Request(
            machine, await guard.LatestReadingAt(command.TenantId, machine.Id, ct), command.NewLastReadAt, command.NewMeters, command.SupersedesReadings,
            command.Note, command.Reference, command.Audit, now);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await corrections.FindByReference(command.TenantId, request.Value.Reference, ct) is { } existing)
        {
            return existing.MachineId == machine.Id && existing.NewLastReadAt == command.NewLastReadAt && existing.NewMeters == command.NewMeters
                && existing.SupersedesReadings == command.SupersedesReadings
                ? existing.Id
                : SlotErrors.DuplicateRequestMismatch;
        }

        corrections.Add(request.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "StateCorrectionRequested", machine.AssetNumber, now));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecideStateCorrectionCommand(TenantId TenantId, Guid CorrectionId, bool Approve, AuditContext Audit);

/// <summary>
/// Düzeltme isteğini onaylar/reddeder. İsteyen kişi karar veremez; süresi dolmuş istek uygulanmaz. Onayda makine istek anındaki
/// halinde değilse (yeni okuma/düzeltme) 409 döner; yeni durum yeniden doğrulanır. Makine satırı eşzamanlılık sürümüyle de korunur.
/// </summary>
public sealed class DecideStateCorrectionHandler(
    ISlotMachineRepository machines, IStateCorrectionRepository corrections, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, CorrectionGuard guard)
    : ICommandHandler<DecideStateCorrectionCommand>
{
    public async Task<Result> Handle(DecideStateCorrectionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var correction = await corrections.Get(command.TenantId, command.CorrectionId, ct);
        if (correction is null)
        {
            return SlotErrors.CorrectionNotFound;
        }

        var now = guard.UtcNow;
        var allowed = correction.CanDecide(command.Audit.Actor, now);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve)
        {
            var machine = await machines.Get(command.TenantId, correction.MachineId, ct);
            if (machine is null)
            {
                return SlotErrors.MachineNotFound;
            }

            var applicable = correction.CheckStillApplicable(machine, await guard.LatestReadingAt(command.TenantId, machine.Id, ct));
            if (applicable.IsFailure)
            {
                return applicable;
            }

            var applied = machine.ApplyCorrectedState(correction.NewLastReadAt, correction.NewMeters, now);
            if (applied.IsFailure)
            {
                return applied;
            }

            machines.Update(machine);
        }

        var decided = correction.Decide(command.Audit, command.Approve, now);
        if (decided.IsFailure)
        {
            return decided;
        }

        corrections.Update(correction);
        outbox.Add(SlotAuditEvents.Change(
            command.TenantId, command.Audit, command.Approve ? "StateCorrectionApproved" : "StateCorrectionRejected", correction.Id.ToString(), now));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListStateCorrectionsQuery(TenantId TenantId, int Take = 100);

/// <summary>Mevcut makine durumu ile önerilen durum yan yana; IsStale = makine istekten sonra değişmiş (onay 409 verir).</summary>
public sealed record StateCorrectionView(
    Guid CorrectionId, Guid MachineId, string AssetNumber, DateTimeOffset? CurrentLastReadAt, SlotMeters? CurrentMeters,
    DateTimeOffset ProposedLastReadAt, SlotMeters ProposedMeters, bool SupersedesReadings, bool IsStale, string Note,
    DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt, Guid RequestedBy);

/// <summary>Bekleyen (süresi dolmamış) düzeltme istekleri.</summary>
public sealed class ListStateCorrectionsHandler(IStateCorrectionRepository corrections, ISlotMachineRepository machines, IClock clock)
    : IQueryHandler<ListStateCorrectionsQuery, IReadOnlyList<StateCorrectionView>>
{
    public async Task<IReadOnlyList<StateCorrectionView>> Handle(ListStateCorrectionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var list = await corrections.ListPending(query.TenantId, clock.UtcNow, Math.Clamp(query.Take, 1, 200), ct);
        var byId = (await machines.GetMany(query.TenantId, list.Select(c => c.MachineId).Distinct().ToList(), ct)).ToDictionary(m => m.Id);
        var views = new List<StateCorrectionView>(list.Count);
        foreach (var c in list)
        {
            var machine = byId.GetValueOrDefault(c.MachineId);
            var stale = machine is null || c.CheckStillApplicable(machine, null).IsFailure;
            views.Add(new StateCorrectionView(
                c.Id, c.MachineId, machine?.AssetNumber ?? string.Empty, machine?.LastReadAt, machine?.LastMeters, c.NewLastReadAt, c.NewMeters,
                c.SupersedesReadings, stale, c.Note, c.RequestedAt, c.ExpiresAt, c.RequestAudit.Actor.Value));
        }

        return views;
    }
}
