using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.Settings;

/// <summary>
/// Ayar değişikliği önerisi (Spec 019 KK4). RequestId istemcinin idempotency anahtarıdır; Document kapsamın JSON belgesidir
/// (alan adları ve biçim için GET /settings/finance varsayılan belgeleri gösterir). Note kişisel veri içermez.
/// </summary>
public sealed record ProposeSettingCommand(TenantId TenantId, Guid RequestId, FacilityPolicyScope Scope, string Document, string? Note, AuditContext Audit);

public sealed record DecideSettingCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

public sealed class ProposeSettingHandler(IFacilitySettingRepository settings, IFacilitySettingQuery query, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposeSettingCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeSettingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await settings.GetProposal(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            var canonical = PolicyCatalog.For(command.Scope).Normalize(command.Document);
            return canonical.IsSuccess && existing.IsSameRequest(command.Scope, canonical.Value, command.Note) ? existing.Id : FinanceErrors.DuplicateKeyMismatch;
        }

        var baseVersion = await query.CurrentVersion(command.TenantId, command.Scope, ct);
        var proposal = FacilitySettingProposal.Propose(command.RequestId, command.TenantId, command.Scope, command.Document, baseVersion, command.Note, command.Audit, clock.UtcNow);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        settings.Add(proposal.Value);
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }
}

/// <summary>İkinci kişi öneriyi onaylar (yeni sürüm eklenir) veya reddeder; öneren karar veremez, eskimiş öneri onaylanamaz.</summary>
public sealed class DecideSettingHandler(IFacilitySettingRepository settings, IFacilitySettingQuery query, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideSettingCommand>
{
    public async Task<Result> Handle(DecideSettingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await settings.GetProposal(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return FinanceErrors.SettingNotFound;
        }

        var current = await query.CurrentVersion(command.TenantId, proposal.Scope, ct);
        var decided = proposal.Decide(command.Approve, current, command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetFacilitySettingsQuery(TenantId TenantId);

/// <summary>Bir kapsamın yürürlükteki belgesi; Version 0 = sabit varsayılan.</summary>
public sealed record SettingView(string Scope, int Version, bool IsDefault, string Document, DateTimeOffset? ApprovedAt, Guid? ApprovedBy);

public sealed record FacilitySettings(IReadOnlyList<SettingView> Items);

public sealed class GetFacilitySettingsHandler(IFacilitySettingQuery query) : IQueryHandler<GetFacilitySettingsQuery, FacilitySettings>
{
    public async Task<FacilitySettings> Handle(GetFacilitySettingsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await query.Current(request.TenantId, ct);
        var items = PolicyCatalog.All.OrderBy(d => d.Scope).Select(d => current.SingleOrDefault(c => c.Scope == d.Scope) is { } c
            ? new SettingView(d.Scope.ToString(), c.Version, false, c.Document, c.ApprovedAt, c.ApprovedBy)
            : new SettingView(d.Scope.ToString(), 0, true, d.DefaultDocument, null, null)).ToList();
        return new FacilitySettings(items);
    }
}

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki öneriler; "ticks.guid".</summary>
public sealed record ListSettingProposalsQuery(TenantId TenantId, FacilityPolicyScope? Scope, DecisionStatus? Status, string? Cursor, int Limit);

public sealed record SettingProposalPage(IReadOnlyList<SettingProposalView> Items, string? NextCursor);

public sealed class ListSettingProposalsHandler(IFacilitySettingQuery query) : IQueryHandler<ListSettingProposalsQuery, SettingProposalPage>
{
    public const int MaxLimit = 100;

    public async Task<SettingProposalPage> Handle(ListSettingProposalsQuery request, CancellationToken ct)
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

        var rows = await query.ListProposals(request.TenantId, new SettingProposalFilter(request.Scope, request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].RequestedAt.UtcTicks}.{items[^1].Id}" : null;
        return new SettingProposalPage(items, next);
    }
}
