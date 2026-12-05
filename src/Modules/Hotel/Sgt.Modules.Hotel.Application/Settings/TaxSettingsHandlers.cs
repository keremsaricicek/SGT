using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Settings;

/// <summary>ProposalId istemci idempotency anahtarıdır (Spec 042 KK8).</summary>
public sealed record ProposeTaxRateCommand(TenantId TenantId, Guid ProposalId, decimal RatePercent, AuditContext Audit);

public sealed class ProposeTaxRateHandler(ITaxSettingsRepository settings, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<ProposeTaxRateCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ProposeTaxRateCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await settings.GetProposal(command.TenantId, command.ProposalId, ct) is { } existing)
        {
            return existing.RatePercent == command.RatePercent ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var proposal = TaxRateProposal.Propose(command.ProposalId, command.TenantId, command.RatePercent, command.Audit, clock.UtcNow);
        if (proposal.IsFailure)
        {
            return proposal.Error;
        }

        settings.Add(proposal.Value);
        await unitOfWork.Commit(ct);
        return proposal.Value.Id;
    }
}

public sealed record DecideTaxRateCommand(TenantId TenantId, Guid ProposalId, bool Approve, AuditContext Audit);

public sealed class DecideTaxRateHandler(ITaxSettingsRepository settings, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DecideTaxRateCommand>
{
    public async Task<Result> Handle(DecideTaxRateCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var proposal = await settings.GetProposal(command.TenantId, command.ProposalId, ct);
        if (proposal is null)
        {
            return HotelErrors.ProposalNotFound;
        }

        var result = proposal.Decide(command.Approve, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetTaxSettingsQuery(TenantId TenantId);

public sealed record TaxProposalView(Guid Id, decimal RatePercent, string Status, Guid ProposedBy, Guid? DecidedBy);

public sealed record TaxSettingsView(decimal DefaultTaxRatePercent, IReadOnlyList<TaxProposalView> Proposals);

public sealed class GetTaxSettingsHandler(ITaxSettingsRepository settings) : IQueryHandler<GetTaxSettingsQuery, TaxSettingsView>
{
    public async Task<TaxSettingsView> Handle(GetTaxSettingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var list = await settings.ListProposals(query.TenantId, ct);
        return new TaxSettingsView(
            await settings.CurrentDefault(query.TenantId, ct),
            list.Select(p => new TaxProposalView(p.Id, p.RatePercent, p.Decision.Status.ToString(), p.Decision.RequestedBy.Value, p.Decision.DecidedBy?.Value)).ToList());
    }
}
