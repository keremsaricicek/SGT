using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Reporting.Application.Ports;
using Sgt.Modules.Reporting.Contracts;
using Sgt.Modules.Reporting.Domain;

namespace Sgt.Modules.Reporting.Application.Official;

/// <summary>Resmi rapor ayar önerisi (Spec 081 KK1). RequestId idempotency anahtarıdır.</summary>
public sealed record ProposeOfficialSettingsCommand(
    TenantId TenantId, Guid RequestId, bool Enabled, IReadOnlyDictionary<string, decimal?>? Thresholds, decimal? TaxPercent, string? TaxNumber, AuditContext Audit);

public sealed record DecideOfficialSettingsCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

public sealed record GetOfficialSettingsQuery(TenantId TenantId);

public sealed record ListOfficialSettingsProposalsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed record OfficialSettingsView(bool Enabled, IReadOnlyDictionary<string, decimal> Thresholds, decimal? TaxPercent, string? TaxNumber);

public sealed record OfficialSettingsProposalPage(IReadOnlyList<OfficialSettingsProposalView> Items, string? NextCursor);

internal static class OfficialSettingsEvents
{
    public static OfficialSettingsChangedV1 Changed(OfficialSettingsProposal p, string kind, AuditContext audit, DateTimeOffset at) => new(
        Guid.NewGuid(), audit.CorrelationId, at, p.TenantId, audit, p.Id, kind, p.Settings.Enabled, p.Settings.TaxPercent, p.Settings.Thresholds);
}

public sealed class ProposeOfficialSettingsHandler(IOfficialSettingsRepository settings, IReportingOutbox outbox, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposeOfficialSettingsCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeOfficialSettingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var parsed = OfficialReportSettings.Create(command.Enabled, command.Thresholds, command.TaxPercent, command.TaxNumber);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var existing = await settings.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.Settings.SameAs(parsed.Value) ? existing.Id : ReportingErrors.DuplicateKeyMismatch;
        }

        if (await settings.HasPending(command.TenantId, ct))
        {
            return ReportingErrors.PendingSettingsProposalExists;
        }

        var at = clock.UtcNow;
        var proposal = OfficialSettingsProposal.Propose(command.RequestId, command.TenantId, parsed.Value, command.Audit, at);
        settings.Add(proposal);
        outbox.Add(OfficialSettingsEvents.Changed(proposal, "Proposed", command.Audit, at));
        await unitOfWork.Commit(ct);
        return proposal.Id;
    }
}

public sealed class DecideOfficialSettingsHandler(IOfficialSettingsRepository settings, IReportingOutbox outbox, IReportingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideOfficialSettingsCommand>
{
    public async Task<Result> Handle(DecideOfficialSettingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await settings.Get(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return ReportingErrors.SettingsProposalNotFound;
        }

        var at = clock.UtcNow;
        var decided = proposal.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        settings.SaveDecision(proposal);
        outbox.Add(OfficialSettingsEvents.Changed(proposal, command.Approve ? "Approved" : "Rejected", command.Audit, at));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class GetOfficialSettingsHandler(IOfficialSettingsRepository settings) : IQueryHandler<GetOfficialSettingsQuery, OfficialSettingsView>
{
    public async Task<OfficialSettingsView> Handle(GetOfficialSettingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var s = await settings.Active(query.TenantId, ct);
        return new OfficialSettingsView(s.Enabled, s.Thresholds, s.TaxPercent, s.TaxNumber);
    }
}

public sealed class ListOfficialSettingsProposalsHandler(IOfficialSettingsRepository settings) : IQueryHandler<ListOfficialSettingsProposalsQuery, OfficialSettingsProposalPage>
{
    public async Task<OfficialSettingsProposalPage> Handle(ListOfficialSettingsProposalsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, 100);
        var parts = request.Cursor?.Split('.', 2);
        DateTimeOffset? before = null;
        Guid? beforeId = null;
        if (parts is { Length: 2 } && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParse(parts[1], out var id))
        {
            before = new DateTimeOffset(ticks, TimeSpan.Zero);
            beforeId = id;
        }

        var rows = await settings.List(request.TenantId, new TargetProposalFilter(request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new OfficialSettingsProposalPage(items, rows.Count > limit ? $"{items[^1].RequestedAt.UtcTicks}.{items[^1].Id}" : null);
    }
}
