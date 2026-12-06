using Sgt.BuildingBlocks;
using Sgt.Modules.Accounting.Application.Ports;
using Sgt.Modules.Accounting.Domain;

namespace Sgt.Modules.Accounting.Application.Mapping;

/// <summary>Varsayılan eşlemeleri yürürlüğe alır. Onaylayan = <c>Audit.Actor</c>; öneren sabit "sistem" kimliğidir (dört göz).</summary>
public sealed record ApplyDefaultMappingsCommand(TenantId TenantId, AuditContext Audit);

public sealed record DefaultMappingsResult(int Applied, int AlreadyMapped, int PendingProposal, IReadOnlyList<string> SkippedInvalid);

public sealed class ApplyDefaultMappingsHandler(
    IMappingRepository mappings, ISourceKeyCatalog catalog, MappingValidator validator, DeterministicIds ids, IAccountingOutbox outbox, IAccountingUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ApplyDefaultMappingsCommand, DefaultMappingsResult>
{
    /// <summary>Varsayılanları öneren sistem kimliği; gerçek bir kullanıcı olamaz, bu yüzden onaylayan kişi her zaman farklıdır.</summary>
    public static readonly UserId SystemActor = new(Guid.Empty);

    public async Task<Result<DefaultMappingsResult>> Handle(ApplyDefaultMappingsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Audit.Actor == SystemActor)
        {
            return FourEyesDecision.SameUser;
        }

        var active = (await mappings.ActiveAll(command.TenantId, ct)).Select(m => m.SourceKey).ToHashSet(StringComparer.Ordinal);
        var system = new AuditContext(SystemActor, "SISTEM", ReasonCode.Of("DEFAULT_MAPPING"), command.Audit.CorrelationId);
        var at = clock.UtcNow;
        var (applied, already, pending) = (0, 0, 0);
        var invalid = new List<string>();
        foreach (var (mapping, index) in DefaultMappingCatalog.All.Select((m, i) => (m, i)))
        {
            if (!catalog.Contains(mapping.SourceKey))
            {
                continue; // katalogda olmayan anahtar (bu dağıtımda tüketicisi yok)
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
                mapping.TaxRatePercent, mapping.TaxAccount, system, at);
            if (proposal.IsFailure)
            {
                return proposal.Error;
            }

            var decided = proposal.Value.Decide(true, command.Audit, at);
            if (decided.IsFailure)
            {
                return decided.Error;
            }

            mappings.Add(proposal.Value);
            outbox.Add(Changes.Of(command.TenantId, command.Audit, at, proposal.Value.Id, "MappingApproved", "Varsayılan: " + ProposeMappingHandler.Describe(mapping)));
            applied++;
        }

        if (applied > 0)
        {
            await unitOfWork.Commit(ct);
        }

        return new DefaultMappingsResult(applied, already, pending, invalid);
    }
}
