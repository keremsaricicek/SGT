using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Counts;

public sealed record RecordDropCountCommand(TenantId TenantId, Guid CountId, string AssetNumber, decimal Counted, string Note, AuditContext Audit);

/// <summary>
/// Kumbara sayımını kaydeder: sayılan nakit ile sayaç drop farkını karşılaştırır, eşik üstünde uyarı üretir. Tutar makinenin para biriminde.
/// CountId istemci idempotency anahtarıdır (aynı içerik aynı sonuç, farklı içerik 409). Kayıt append-only.
/// </summary>
public sealed class RecordDropCountHandler(
    ISlotMachineRepository machines, IDropCountRepository counts, IAlertRepository alerts, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RecordDropCountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RecordDropCountCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var machine = await machines.GetByAsset(command.TenantId, command.AssetNumber ?? string.Empty, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        if (await counts.Get(command.TenantId, command.CountId, ct) is { } existing)
        {
            return existing.MachineId == machine.Id && existing.Counted == command.Counted ? existing.Id : SlotErrors.DuplicateRequestMismatch;
        }

        var now = clock.UtcNow;
        var previous = await counts.LatestValidMeterDrop(command.TenantId, machine.Id, ct);
        var created = SlotDropCount.Create(command.CountId, machine, clock.LocalToday(), command.Counted, previous, command.Note, command.Audit, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var count = created.Value;
        counts.Add(count);
        if (count.OverThreshold && !await alerts.ExistsOpen(command.TenantId, machine.Id, AlertKind.DropVariance, ct))
        {
            alerts.Add(MeterAlert.DropVarianceExceeded(command.TenantId, machine.Id, machine.AssetNumber, count.Variance!.Value, DropVariancePolicy.ThresholdFor(count.MeterDelta!.Value), now));
        }

        outbox.Add(new SlotDropCountedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, count.Id, count.AssetNumber, count.Currency, count.Counted,
            count.MeterDrop, count.Variance ?? 0, count.OverThreshold, null));
        await unitOfWork.Commit(ct);
        return count.Id;
    }
}

public sealed record ListDropCountsQuery(TenantId TenantId, Guid? MachineId, int Take = 100);

public sealed record DropCountView(
    Guid CountId, string AssetNumber, string Currency, DateOnly BusinessDate, decimal Counted, decimal MeterDrop, decimal? MeterDelta, decimal? Variance,
    bool OverThreshold, bool IsReversed, string Note, DateTimeOffset CountedAt);

public sealed class ListDropCountsHandler(IDropCountRepository counts) : IQueryHandler<ListDropCountsQuery, IReadOnlyList<DropCountView>>
{
    public async Task<IReadOnlyList<DropCountView>> Handle(ListDropCountsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await counts.List(query.TenantId, query.MachineId, Math.Clamp(query.Take, 1, 200), ct))
            .Select(e => new DropCountView(
                e.Count.Id, e.Count.AssetNumber, e.Count.Currency, e.Count.BusinessDate, e.Count.Counted, e.Count.MeterDrop, e.Count.MeterDelta, e.Count.Variance,
                e.Count.OverThreshold, e.IsReversed, e.Count.Note, e.Count.CountedAt)).ToList();
    }
}

public sealed record RequestDropReversalCommand(TenantId TenantId, Guid ReversalId, Guid CountId, string Note, AuditContext Audit);

/// <summary>Sayım düzeltmesi isteği (ters kayıt): orijinal sayıma bağlı, sayım başına tek seferlik; dört göz onayı gerekir.</summary>
public sealed class RequestDropReversalHandler(IDropCountRepository counts, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestDropReversalCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestDropReversalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await counts.GetReversal(command.TenantId, command.ReversalId, ct) is { } existing)
        {
            return existing.CountId == command.CountId ? existing.Id : SlotErrors.DuplicateRequestMismatch;
        }

        if (await counts.Get(command.TenantId, command.CountId, ct) is null)
        {
            return SlotErrors.DropCountNotFound;
        }

        if (await counts.HasActiveReversal(command.TenantId, command.CountId, ct))
        {
            return SlotErrors.DropCountAlreadyReversed;
        }

        var now = clock.UtcNow;
        var request = DropCountReversal.Request(command.ReversalId, command.TenantId, command.CountId, command.Note, command.Audit, now);
        if (request.IsFailure)
        {
            return request.Error;
        }

        counts.AddReversal(request.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "DropReversalRequested", command.CountId.ToString(), now));
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecideDropReversalCommand(TenantId TenantId, Guid ReversalId, bool Approve, AuditContext Audit);

/// <summary>Ters kaydı onaylar/reddeder (isteyen karar veremez). Onayda <see cref="SlotDropCountedV1"/> negatif tutarla yayımlanır.</summary>
public sealed class DecideDropReversalHandler(IDropCountRepository counts, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock) : ICommandHandler<DecideDropReversalCommand>
{
    public async Task<Result> Handle(DecideDropReversalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reversal = await counts.GetReversal(command.TenantId, command.ReversalId, ct);
        if (reversal is null)
        {
            return SlotErrors.ReversalNotFound;
        }

        var count = await counts.Get(command.TenantId, reversal.CountId, ct);
        if (count is null)
        {
            return SlotErrors.DropCountNotFound;
        }

        var now = clock.UtcNow;
        var decided = reversal.Decide(command.Audit, command.Approve, now);
        if (decided.IsFailure)
        {
            return decided;
        }

        counts.UpdateReversal(reversal);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, command.Approve ? "DropReversalApproved" : "DropReversalRejected", reversal.Id.ToString(), now));
        if (command.Approve)
        {
            outbox.Add(new SlotDropCountedV1(
                Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, reversal.Id, count.AssetNumber, count.Currency, -count.Counted,
                count.MeterDrop, 0, false, count.Id));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListDropReversalsQuery(TenantId TenantId, int Take = 100);

public sealed record DropReversalView(Guid ReversalId, Guid CountId, string Note, DateTimeOffset RequestedAt, Guid RequestedBy);

public sealed class ListDropReversalsHandler(IDropCountRepository counts) : IQueryHandler<ListDropReversalsQuery, IReadOnlyList<DropReversalView>>
{
    public async Task<IReadOnlyList<DropReversalView>> Handle(ListDropReversalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await counts.ListPendingReversals(query.TenantId, Math.Clamp(query.Take, 1, 200), ct))
            .Select(r => new DropReversalView(r.Id, r.CountId, r.Note, r.RequestedAt, r.RequestAudit.Actor.Value)).ToList();
    }
}
