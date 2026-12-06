using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Mapping;

/// <summary>
/// Varsayılan eşlemeleri BEKLEYEN öneri olarak oluşturur (Spec 052 KK2). Öneren işlemi yapan gerçek kullanıcıdır; onay ayrı bir adımda, FARKLI bir kullanıcıyla verilir
/// (<see cref="ApproveDefaultMappingsCommand"/> ya da tek tek karar ucu). Dört göz hiçbir yerde atlanmaz.
/// </summary>
public sealed record ApplyDefaultMappingsCommand(TenantId TenantId, AuditContext Audit);

public sealed record DefaultMappingsResult(int Proposed, int AlreadyMapped, int PendingProposal, IReadOnlyList<string> SkippedInvalid);

public sealed class ApplyDefaultMappingsHandler(
    IMappingRepository mappings, ISourceKeyCatalog catalog, MappingValidator validator, DeterministicIds ids, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ApplyDefaultMappingsCommand, DefaultMappingsResult>
{
    /// <summary>Tohum önerilerinin gerekçe kodu; toplu onay yalnız bu kodlu, katalogla birebir aynı önerileri onaylar.</summary>
    public const string DefaultReason = "DEFAULT_MAPPING";

    public async Task<Result<DefaultMappingsResult>> Handle(ApplyDefaultMappingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var active = (await mappings.ActiveAll(command.TenantId, ct)).Select(m => m.SourceKey).ToHashSet(StringComparer.Ordinal);
        var audit = command.Audit with { Reason = ReasonCode.Of(DefaultReason) };
        var at = clock.UtcNow;
        var (proposed, already, pending) = (0, 0, 0);
        var invalid = new List<string>();
        foreach (var (mapping, index) in DefaultMappingCatalog.All.Select((m, i) => (m, i)))
        {
            if (!catalog.Contains(mapping.SourceKey))
            {
                continue;
            }

            if (active.Contains(mapping.SourceKey))
            {
                already++;
                continue;
            }

            if (await mappings.HasPending(command.TenantId, mapping.SourceKey, ct))
            {
                pending++;
                continue;
            }

            if (await validator.Validate(command.TenantId, mapping, ct) is not null)
            {
                invalid.Add(mapping.SourceKey);
                continue;
            }

            var proposal = MappingProposal.Propose(
                ids.For(command.TenantId, Guid.Empty, index, "default-mapping:" + mapping.SourceKey), command.TenantId, mapping.SourceKey, mapping.DebitAccount, mapping.CreditAccount,
                mapping.TaxRatePercent, mapping.TaxAccount, audit, at);
            if (proposal.IsFailure)
            {
                return proposal.Error;
            }

            mappings.Add(proposal.Value);
            outbox.Add(Changes.Of(command.TenantId, audit, at, proposal.Value.Id, "MappingProposed", "Varsayılan: " + ProposeMappingHandler.Describe(mapping)));
            proposed++;
        }

        if (proposed > 0)
        {
            await unitOfWork.Commit(ct);
        }

        return new DefaultMappingsResult(proposed, already, pending, invalid);
    }
}

/// <summary>Bekleyen tohum önerilerini toplu onaylar. Her öneri ayrı ayrı dört göz denetiminden geçer: öneren onaylayamaz (atlanır, sayılır); hesaplar yeniden doğrulanır.</summary>
public sealed record ApproveDefaultMappingsCommand(TenantId TenantId, AuditContext Audit);

public sealed record ApproveDefaultsResult(int Approved, int SkippedSameUser, int SkippedOther);

public sealed class ApproveDefaultMappingsHandler(IMappingRepository mappings, MappingValidator validator, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ApproveDefaultMappingsCommand, ApproveDefaultsResult>
{
    private const int MaxBatch = 200;

    public async Task<Result<ApproveDefaultsResult>> Handle(ApproveDefaultMappingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var at = clock.UtcNow;
        var pending = await mappings.List(command.TenantId, new MappingPageRequest(DecisionStatus.Pending, null, null, MaxBatch), ct);
        var (approved, sameUser, other) = (0, 0, 0);
        foreach (var listed in pending)
        {
            // Liste izlenmeyen satır döner; karar yazımı için aynı öneri izlenen biçimde yeniden okunur.
            var proposal = await mappings.Get(command.TenantId, listed.Id, ct) ?? listed;
            var isDefault = proposal.RequestAudit.Reason.Value == ApplyDefaultMappingsHandler.DefaultReason
                && DefaultMappingCatalog.All.Any(d => d == proposal.Mapping);
            if (!isDefault)
            {
                other++;
                continue;
            }

            if (proposal.Decision.CanDecide(command.Audit.Actor).IsFailure)
            {
                sameUser++;
                continue;
            }

            if (await validator.Validate(command.TenantId, proposal.Mapping, ct) is not null)
            {
                other++;
                continue;
            }

            if (proposal.Decide(true, command.Audit, at).IsFailure)
            {
                other++;
                continue;
            }

            mappings.SaveDecision(proposal);
            outbox.Add(Changes.Of(command.TenantId, command.Audit, at, proposal.Id, "MappingApproved", "Varsayılan: " + ProposeMappingHandler.Describe(proposal.Mapping)));
            approved++;
        }

        if (approved > 0)
        {
            await unitOfWork.Commit(ct);
        }

        return new ApproveDefaultsResult(approved, sameUser, other);
    }
}
