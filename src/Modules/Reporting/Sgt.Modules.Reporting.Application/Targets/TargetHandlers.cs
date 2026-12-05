using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Contracts;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Targets;

/// <summary>Hedef/bütçe önerisi (Spec 030 KK7-KK8). RequestId istemcinin idempotency anahtarıdır.</summary>
public sealed record ProposeTargetCommand(
    TenantId TenantId, Guid RequestId, TargetPeriod Period, TargetKind Kind, string Currency, decimal Amount, string? Note, AuditContext Audit);

public sealed record DecideTargetCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

public sealed class ProposeTargetHandler(ITargetRepository targets, IReportingOutbox outbox, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposeTargetCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeTargetCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await targets.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.Period, command.Kind, command.Currency, command.Amount, command.Note)
                ? existing.Id
                : ReportingErrors.DuplicateKeyMismatch;
        }

        var at = clock.UtcNow;
        var proposal = PerformanceTargetProposal.Propose(
            command.RequestId, command.TenantId, command.Period, command.Kind, command.Currency, command.Amount, command.Note, command.Audit, at);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        if (await targets.HasPending(command.TenantId, proposal.Value.Period, proposal.Value.Kind, proposal.Value.Currency, ct))
        {
            return ReportingErrors.PendingProposalExists;
        }

        targets.Add(proposal.Value);
        outbox.Add(Changed(proposal.Value, "Proposed", command.Audit, at));
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }

    internal static PerformanceTargetChangedV1 Changed(PerformanceTargetProposal p, string kind, AuditContext audit, DateTimeOffset at) => new(
        Guid.NewGuid(), audit.CorrelationId, at, p.TenantId, audit, p.Id, kind, p.Period.ToString(), p.Kind.ToString(), p.Currency, p.Amount);
}

/// <summary>İkinci kişi öneriyi onaylar veya reddeder; öneren karar veremez.</summary>
public sealed class DecideTargetHandler(ITargetRepository targets, IReportingOutbox outbox, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideTargetCommand>
{
    public async Task<Result> Handle(DecideTargetCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await targets.Get(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return ReportingErrors.TargetNotFound;
        }

        var at = clock.UtcNow;
        var decided = proposal.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        targets.SaveDecision(proposal);
        outbox.Add(ProposeTargetHandler.Changed(proposal, command.Approve ? "Approved" : "Rejected", command.Audit, at));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki öneriler; "ticks.guid".</summary>
public sealed record ListTargetProposalsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed record TargetProposalPage(IReadOnlyList<TargetProposalView> Items, string? NextCursor);

public sealed class ListTargetProposalsHandler(ITargetRepository targets) : IQueryHandler<ListTargetProposalsQuery, TargetProposalPage>
{
    public const int MaxLimit = 100;

    public async Task<TargetProposalPage> Handle(ListTargetProposalsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var parts = request.Cursor?.Split('.', 2);
        DateTimeOffset? before = null;
        Guid? beforeId = null;
        if (parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id))
        {
            before = new DateTimeOffset(ticks, TimeSpan.Zero);
            beforeId = id;
        }

        var rows = await targets.List(request.TenantId, new TargetProposalFilter(request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].RequestedAt.UtcTicks}.{items[^1].Id}" : null;
        return new TargetProposalPage(items, next);
    }
}
