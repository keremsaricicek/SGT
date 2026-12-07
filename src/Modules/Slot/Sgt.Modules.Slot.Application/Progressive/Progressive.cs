using Sgt.BuildingBlocks;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Progressive;

/// <summary>JackpotId istemci idempotency anahtarıdır. Ad serbest metindir: kişisel/sağlık verisi yazılmaz.</summary>
public sealed record DefineProgressiveCommand(
    TenantId TenantId, Guid JackpotId, string Code, string Name, ProgressiveLevel Level, string Currency, decimal Seed, decimal ContributionPercent, decimal? Ceiling, AuditContext Audit);

public sealed class DefineProgressiveHandler(IProgressiveRepository jackpots, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DefineProgressiveCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineProgressiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await jackpots.Get(command.TenantId, command.JackpotId, ct) is { } existing)
        {
            return existing.SameDefinition(command.Code, command.Name, command.Level, command.Currency, command.Seed, command.ContributionPercent, command.Ceiling)
                ? existing.Id
                : ProgressiveErrors.DuplicateMismatch;
        }

        var now = clock.UtcNow;
        var jackpot = ProgressiveJackpot.Define(
            command.JackpotId, command.TenantId, command.Code, command.Name, command.Level, command.Currency, command.Seed, command.ContributionPercent, command.Ceiling, now);
        if (jackpot.IsFailure)
        {
            return jackpot.Error;
        }

        if (await jackpots.CodeExists(command.TenantId, jackpot.Value.Code, ct))
        {
            return ProgressiveErrors.CodeTaken;
        }

        jackpots.Add(jackpot.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ProgressiveDefined", $"{jackpot.Value.Code} {jackpot.Value.Level}", now));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return ProgressiveErrors.CodeTaken;
        }

        return jackpot.Value.Id;
    }
}

public sealed record SetProgressiveActiveCommand(TenantId TenantId, Guid JackpotId, bool Active, AuditContext Audit);

public sealed class SetProgressiveActiveHandler(IProgressiveRepository jackpots, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<SetProgressiveActiveCommand>
{
    public async Task<Result> Handle(SetProgressiveActiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var jackpot = await jackpots.Get(command.TenantId, command.JackpotId, ct);
        if (jackpot is null)
        {
            return ProgressiveErrors.NotFound;
        }

        if (!jackpot.SetActive(command.Active))
        {
            return Result.Success();
        }

        jackpots.Update(jackpot);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, command.Active ? "ProgressiveActivated" : "ProgressiveDeactivated", jackpot.Code, clock.UtcNow));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>RequestId idempotency anahtarıdır; ContributionBase jackpot para biriminde oynanan tutardır (ör. coin-in farkı).</summary>
public sealed record ContributeProgressiveCommand(TenantId TenantId, Guid JackpotId, Guid RequestId, decimal ContributionBase, AuditContext Audit);

public sealed record ContributionResult(decimal Contribution, decimal Balance);

/// <summary>Katkı ekler. Tekrar istekte yeniden hesaplanmaz: SAKLANAN katkı ve o anki bakiye döner. Eşzamanlı katkı xmin ile 409.</summary>
public sealed class ContributeProgressiveHandler(IProgressiveRepository jackpots, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ContributeProgressiveCommand, ContributionResult>
{
    public async Task<Result<ContributionResult>> Handle(ContributeProgressiveCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var jackpot = await jackpots.Get(command.TenantId, command.JackpotId, ct);
        if (jackpot is null)
        {
            return ProgressiveErrors.NotFound;
        }

        if (await jackpots.GetMovement(command.TenantId, ProgressiveMovementKind.Contribution, command.RequestId, ct) is { } existing)
        {
            return existing.JackpotId == command.JackpotId && existing.Base == command.ContributionBase
                ? new ContributionResult(existing.Delta, jackpot.Balance)
                : ProgressiveErrors.DuplicateMismatch;
        }

        if (command.ContributionBase > ProgressiveJackpot.ManualContributionLimit)
        {
            return ProgressiveErrors.ManualLimitExceeded;
        }

        // Bekleyen vuruş varken bakiye donar: onaylanan ödül istek anındaki tutarla aynı kalır.
        if (await jackpots.HasPendingHit(command.TenantId, jackpot.Id, ct))
        {
            return ProgressiveErrors.ContributionsFrozen;
        }

        var amount = jackpot.ComputeContribution(command.ContributionBase);
        if (amount.IsFailure)
        {
            return amount.Error;
        }

        var applied = jackpot.Contribute(amount.Value);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        jackpots.Update(jackpot);
        jackpots.AddMovement(new ProgressiveMovement(
            command.RequestId, command.TenantId, jackpot.Id, ProgressiveMovementKind.Contribution, amount.Value, jackpot.Balance, command.ContributionBase, command.Audit, clock.UtcNow));
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ProgressiveContribution", $"{jackpot.Code} taban {command.ContributionBase} katkı {amount.Value} {jackpot.Currency}", clock.UtcNow));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return Error409;
        }

        return new ContributionResult(amount.Value, jackpot.Balance);
    }

    private static readonly Error Error409 = new("Slot.Progressive.Conflict", "Jackpot aynı anda değiştirildi; isteği tekrarlayın.", ErrorKind.Conflict);
}

public sealed record RequestProgressiveHitCommand(TenantId TenantId, Guid HitId, Guid JackpotId, string AssetNumber, string Note, AuditContext Audit);

public sealed class RequestProgressiveHitHandler(
    IProgressiveRepository jackpots, ISlotMachineRepository machines, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestProgressiveHitCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestProgressiveHitCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var asset = (command.AssetNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (await jackpots.GetHit(command.TenantId, command.HitId, ct) is { } existing)
        {
            return existing.SameRequest(command.JackpotId, asset, command.Note) ? existing.Id : ProgressiveErrors.DuplicateMismatch;
        }

        var jackpot = await jackpots.Get(command.TenantId, command.JackpotId, ct);
        if (jackpot is null)
        {
            return ProgressiveErrors.NotFound;
        }

        if (!jackpot.IsActive)
        {
            return ProgressiveErrors.Inactive;
        }

        if (await machines.GetByAsset(command.TenantId, asset, ct) is null)
        {
            return SlotErrors.MachineNotFound;
        }

        if (await jackpots.HasPendingHit(command.TenantId, jackpot.Id, ct))
        {
            return ProgressiveErrors.HitAlreadyPending;
        }

        var now = clock.UtcNow;
        var expected = jackpot.Balance - jackpot.Seed;
        if (expected <= 0)
        {
            return ProgressiveErrors.NothingToAward;
        }

        var hit = ProgressiveHit.Request(command.HitId, command.TenantId, jackpot.Id, asset, command.Note, expected, command.Audit, now);
        if (hit.IsFailure)
        {
            return hit.Error;
        }

        jackpots.AddHit(hit.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ProgressiveHitRequested", $"{jackpot.Code} {asset}", now));
        await unitOfWork.Commit(ct);
        return hit.Value.Id;
    }
}

public sealed record DecideProgressiveHitCommand(TenantId TenantId, Guid HitId, bool Approve, decimal ExpectedAmount, AuditContext Audit);

/// <summary>Dört göz: isteyen onaylayamaz. Onayda güncel bakiye okunur; ödül = bakiye − seed; bakiye seed'e döner (Hit hareketi, deterministik RequestId = HitId).</summary>
public sealed class DecideProgressiveHitHandler(IProgressiveRepository jackpots, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideProgressiveHitCommand>
{
    public async Task<Result> Handle(DecideProgressiveHitCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var hit = await jackpots.GetHit(command.TenantId, command.HitId, ct);
        if (hit is null)
        {
            return ProgressiveErrors.HitNotFound;
        }

        var now = clock.UtcNow;
        var allowed = hit.Decision.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (!command.Approve)
        {
            hit.Reject(command.Audit.Actor, now);
            jackpots.UpdateHit(hit);
            outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ProgressiveHitRejected", hit.Id.ToString(), now));
            await unitOfWork.Commit(ct);
            return Result.Success();
        }

        var jackpot = await jackpots.Get(command.TenantId, hit.JackpotId, ct);
        if (jackpot is null)
        {
            return ProgressiveErrors.NotFound;
        }

        var current = jackpot.Balance - jackpot.Seed;
        if (current != hit.ExpectedAward || current != command.ExpectedAmount)
        {
            return ProgressiveErrors.AmountChanged;
        }

        var award = jackpot.ApplyHit();
        if (award.IsFailure)
        {
            return award;
        }

        hit.Approve(command.Audit.Actor, award.Value, now);
        jackpots.Update(jackpot);
        jackpots.UpdateHit(hit);
        jackpots.AddMovement(new ProgressiveMovement(hit.Id, command.TenantId, jackpot.Id, ProgressiveMovementKind.Hit, -award.Value, jackpot.Balance, null, command.Audit, now));
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "ProgressiveHitApproved", $"{jackpot.Code} {award.Value} {jackpot.Currency}", now));
        outbox.Add(new ProgressiveJackpotHitV1(
            Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, jackpot.Id, hit.Id, jackpot.Code, hit.AssetNumber, jackpot.Currency, award.Value));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ProgressiveView(Guid Id, string Code, string Name, string Level, string Currency, decimal Seed, decimal ContributionPercent, decimal? Ceiling, decimal Balance, bool IsActive);

public sealed record ListProgressivesQuery(TenantId TenantId, int Take = 100);

public sealed class ListProgressivesHandler(IProgressiveRepository jackpots) : IQueryHandler<ListProgressivesQuery, IReadOnlyList<ProgressiveView>>
{
    public async Task<IReadOnlyList<ProgressiveView>> Handle(ListProgressivesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await jackpots.List(query.TenantId, Math.Clamp(query.Take, 1, 200), ct))
            .Select(j => new ProgressiveView(j.Id, j.Code, j.Name, j.Level.ToString(), j.Currency, j.Seed, j.ContributionPercent, j.Ceiling, j.Balance, j.IsActive)).ToList();
    }
}

public sealed record ProgressiveHitView(Guid HitId, Guid JackpotId, string AssetNumber, decimal ExpectedAward, string Status, DateTimeOffset RequestedAt, Guid RequestedBy);

public sealed record ListProgressiveHitsQuery(TenantId TenantId, bool PendingOnly, int Take = 100);

public sealed class ListProgressiveHitsHandler(IProgressiveRepository jackpots) : IQueryHandler<ListProgressiveHitsQuery, IReadOnlyList<ProgressiveHitView>>
{
    public async Task<IReadOnlyList<ProgressiveHitView>> Handle(ListProgressiveHitsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await jackpots.ListHits(query.TenantId, query.PendingOnly, Math.Clamp(query.Take, 1, 200), ct))
            .Select(h => new ProgressiveHitView(h.Id, h.JackpotId, h.AssetNumber, h.ExpectedAward, h.Decision.Status.ToString(), h.RequestedAt, h.RequestAudit.Actor.Value)).ToList();
    }
}

public sealed record ProgressiveMovementsQuery(TenantId TenantId, Guid JackpotId, int Take = 100);

public sealed record ProgressiveMovementView(Guid RequestId, string Kind, decimal Delta, decimal BalanceAfter, decimal? Base, DateTimeOffset At);

public sealed class ProgressiveMovementsHandler(IProgressiveRepository jackpots) : IQueryHandler<ProgressiveMovementsQuery, IReadOnlyList<ProgressiveMovementView>>
{
    public async Task<IReadOnlyList<ProgressiveMovementView>> Handle(ProgressiveMovementsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await jackpots.Movements(query.TenantId, query.JackpotId, Math.Clamp(query.Take, 1, 200), ct))
            .Select(m => new ProgressiveMovementView(m.RequestId, m.Kind.ToString(), m.Delta, m.BalanceAfter, m.Base, m.At)).ToList();
    }
}
