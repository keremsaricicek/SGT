using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Corrections;

public sealed record RequestStateCorrectionCommand(
    TenantId TenantId, string AssetNumber, DateTimeOffset NewLastReadAt, SlotMeters NewMeters, string Note, string Reference, AuditContext Audit);

/// <summary>
/// Supervisor makinenin son okuma durumunun düzeltilmesini ister (ör. ileri tarihli hatalı okuma sonrası). Dört göz: ikinci kişi onaylar.
/// Aynı referans aynı içerikle tekrar gelirse mevcut isteğin kimliği döner.
/// </summary>
public sealed class RequestStateCorrectionHandler(
    ISlotMachineRepository machines, IStateCorrectionRepository corrections, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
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

        var request = StateCorrection.Request(
            command.TenantId, machine.Id, command.NewLastReadAt, command.NewMeters, command.Note, command.Reference, command.Audit, clock.UtcNow);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await corrections.FindByReference(command.TenantId, request.Value.Reference, ct) is { } existing)
        {
            return existing.MachineId == machine.Id && existing.NewLastReadAt == command.NewLastReadAt && existing.NewMeters == command.NewMeters
                ? existing.Id
                : SlotErrors.DuplicateRequestMismatch;
        }

        corrections.Add(request.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "StateCorrectionRequested", machine.AssetNumber, clock.UtcNow));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecideStateCorrectionCommand(TenantId TenantId, Guid CorrectionId, bool Approve, AuditContext Audit);

/// <summary>
/// Düzeltme isteğini onaylar/reddeder. İsteyen kişi karar veremez; onayda yeni durum yeniden doğrulanır ve makineye uygulanır.
/// </summary>
public sealed class DecideStateCorrectionHandler(
    ISlotMachineRepository machines, IStateCorrectionRepository corrections, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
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

        var allowed = correction.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var now = clock.UtcNow;
        if (command.Approve)
        {
            var machine = await machines.Get(command.TenantId, correction.MachineId, ct);
            if (machine is null)
            {
                return SlotErrors.MachineNotFound;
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

public sealed record StateCorrectionView(
    Guid CorrectionId, Guid MachineId, DateTimeOffset NewLastReadAt, SlotMeters NewMeters, string Note, DateTimeOffset RequestedAt, Guid RequestedBy);

/// <summary>Bekleyen düzeltme istekleri.</summary>
public sealed class ListStateCorrectionsHandler(IStateCorrectionRepository corrections) : IQueryHandler<ListStateCorrectionsQuery, IReadOnlyList<StateCorrectionView>>
{
    public async Task<IReadOnlyList<StateCorrectionView>> Handle(ListStateCorrectionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var list = await corrections.ListPending(query.TenantId, Math.Clamp(query.Take, 1, 200), ct);
        return list.Select(c => new StateCorrectionView(c.Id, c.MachineId, c.NewLastReadAt, c.NewMeters, c.Note, c.RequestedAt, c.RequestAudit.Actor.Value)).ToList();
    }
}
