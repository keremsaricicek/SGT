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

/// <summary>Cursor: önceki yanıtın NextProposalCursor değeri; Limit 1–100 (varsayılan 50).</summary>
public sealed record GetTaxSettingsQuery(TenantId TenantId, string? Cursor = null, int Limit = 50);

public sealed record TaxProposalView(Guid Id, decimal RatePercent, string Status, Guid ProposedBy, Guid? DecidedBy);

/// <summary>HasMoreProposals true ise öneri listesi kesilmiştir; NextProposalCursor ile devam edilir.</summary>
public sealed record TaxSettingsView(decimal DefaultTaxRatePercent, IReadOnlyList<TaxProposalView> Proposals, bool HasMoreProposals = false, string? NextProposalCursor = null);

public sealed class GetTaxSettingsHandler(ITaxSettingsRepository settings) : IQueryHandler<GetTaxSettingsQuery, Result<TaxSettingsView>>
{
    public async Task<Result<TaxSettingsView>> Handle(GetTaxSettingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        DateTimeOffset? beforeAt = null;
        Guid? beforeId = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            var parts = query.Cursor.Split('.', 2);
            if (parts.Length != 2 || !long.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks)
                || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParse(parts[1], out var id))
            {
                return HotelErrors.InvalidCursor;
            }

            (beforeAt, beforeId) = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }

        var limit = Math.Clamp(query.Limit <= 0 ? 50 : query.Limit, 1, 100);
        var rows = await settings.ListProposals(query.TenantId, beforeAt, beforeId, limit + 1, ct);
        var page = rows.Take(limit).ToList();
        var hasMore = rows.Count > limit;
        return new TaxSettingsView(
            await settings.CurrentDefault(query.TenantId, ct),
            page.Select(p => new TaxProposalView(p.Id, p.RatePercent, p.Decision.Status.ToString(), p.Decision.RequestedBy.Value, p.Decision.DecidedBy?.Value)).ToList(),
            hasMore, hasMore ? $"{page[^1].ProposedAt.UtcTicks}.{page[^1].Id}" : null);
    }
}
