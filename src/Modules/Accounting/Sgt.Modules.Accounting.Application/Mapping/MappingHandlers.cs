using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Application.Posting;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Mapping;

/// <summary>RequestId istemcinin idempotency anahtarıdır. TaxRatePercent yapılandırılır; kodda sabit vergi oranı yoktur.</summary>
public sealed record ProposeMappingCommand(
    TenantId TenantId, Guid RequestId, string SourceKey, string DebitAccount, string CreditAccount, decimal? TaxRatePercent, string? TaxAccount, AuditContext Audit);

public sealed record DecideMappingCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

public sealed record ListMappingProposalsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed record ListActiveMappingsQuery(TenantId TenantId);

public sealed record ListSourceKeysQuery;

/// <summary>Eşleme kaynak anahtarı kataloğunda olmalı; borç, alacak ve vergi hesapları kayıtlı ve aktif olmalı (öneride ve onayda).</summary>
public sealed class MappingValidator(ISourceKeyCatalog catalog, AccountValidator accounts)
{
    public async Task<Error?> Validate(TenantId tenantId, PostingMapping mapping, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (!catalog.Contains(mapping.SourceKey))
        {
            return AccountingErrors.UnknownSourceKey;
        }

        var codes = mapping.TaxAccount is null ? [mapping.DebitAccount, mapping.CreditAccount] : new[] { mapping.DebitAccount, mapping.CreditAccount, mapping.TaxAccount };
        return await accounts.EnsureActive(tenantId, codes, ct);
    }
}

public sealed class ProposeMappingHandler(IMappingRepository mappings, MappingValidator validator, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ProposeMappingCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeMappingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var at = clock.UtcNow;
        var proposal = MappingProposal.Propose(
            command.RequestId, command.TenantId, command.SourceKey, command.DebitAccount, command.CreditAccount, command.TaxRatePercent, command.TaxAccount, command.Audit, at);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        var existing = await mappings.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(proposal.Value.Mapping) ? existing.Id : AccountingErrors.DuplicateRequestMismatch;
        }

        if (await validator.Validate(command.TenantId, proposal.Value.Mapping, ct) is { } invalid)
        {
            return invalid;
        }

        if (await mappings.HasPending(command.TenantId, proposal.Value.Mapping.SourceKey, ct))
        {
            return AccountingErrors.PendingMappingExists;
        }

        mappings.Add(proposal.Value);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, proposal.Value.Id, "MappingProposed", Describe(proposal.Value.Mapping)));
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }

    internal static string Describe(PostingMapping m) =>
        $"{m.SourceKey}: borç {m.DebitAccount}, alacak {m.CreditAccount}, vergi {(m.TaxRatePercent is { } rate ? rate.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-")} {m.TaxAccount}".TrimEnd();
}

/// <summary>İkinci kişi onaylar/reddeder; öneren karar veremez. Onayda hesaplar yeniden doğrulanır.</summary>
public sealed class DecideMappingHandler(IMappingRepository mappings, MappingValidator validator, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideMappingCommand>
{
    public async Task<Result> Handle(DecideMappingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await mappings.Get(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return AccountingErrors.MappingProposalNotFound;
        }

        var allowed = proposal.Decision.CanDecide(command.Audit.Actor);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        if (command.Approve && await validator.Validate(command.TenantId, proposal.Mapping, ct) is { } invalid)
        {
            return invalid;
        }

        var at = clock.UtcNow;
        var decided = proposal.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        mappings.SaveDecision(proposal);
        outbox.Add(Changes.Of(command.TenantId, command.Audit, at, proposal.Id, command.Approve ? "MappingApproved" : "MappingRejected", ProposeMappingHandler.Describe(proposal.Mapping)));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class ListMappingProposalsHandler(IMappingRepository mappings) : IQueryHandler<ListMappingProposalsQuery, Result<MappingProposalPage>>
{
    public async Task<Result<MappingProposalPage>> Handle(ListMappingProposalsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var cursor = Cursors.Parse(query.Cursor);
        if (!cursor.Valid)
        {
            return AccountingErrors.InvalidPage;
        }

        var limit = Cursors.Limit(query.Limit);
        var rows = await mappings.List(query.TenantId, new MappingPageRequest(query.Status, cursor.At, cursor.Id, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var views = items.Select(p => new MappingProposalView(
            p.Id, ToView(p.Mapping), p.Decision.Status.ToString(), p.RequestedAt, p.RequestAudit.Actor.Value, p.Decision.DecidedBy?.Value, p.Decision.DecidedAt)).ToList();
        return new MappingProposalPage(views, rows.Count > limit ? Cursors.Encode(items[^1].RequestedAt, items[^1].Id) : null);
    }

    internal static MappingView ToView(PostingMapping m) => new(m.SourceKey, m.DebitAccount, m.CreditAccount, m.TaxRatePercent, m.TaxAccount);
}

public sealed class ListActiveMappingsHandler(IMappingRepository mappings) : IQueryHandler<ListActiveMappingsQuery, IReadOnlyList<MappingView>>
{
    public async Task<IReadOnlyList<MappingView>> Handle(ListActiveMappingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await mappings.ActiveAll(query.TenantId, ct)).Select(ListMappingProposalsHandler.ToView).ToList();
    }
}

public sealed class ListSourceKeysHandler(ISourceKeyCatalog catalog) : IQueryHandler<ListSourceKeysQuery, IReadOnlyList<SourceKeyInfo>>
{
    public Task<IReadOnlyList<SourceKeyInfo>> Handle(ListSourceKeysQuery query, CancellationToken ct) => Task.FromResult(catalog.All);
}
