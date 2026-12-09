using Sgt.BuildingBlocks;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Domain;

namespace Sgt.Modules.FoodBeverage.Application.Tabs;

/// <summary>RequestId istemci idempotency anahtarıdır. Note'a kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RequestPaymentCorrectionCommand(TenantId TenantId, Guid TabId, Guid PaymentId, Guid RequestId, string Note, AuditContext Audit);

public sealed record DecidePaymentCorrectionCommand(TenantId TenantId, Guid TabId, Guid RequestId, bool Approve, AuditContext Audit);

public sealed record PaymentCorrectionView(Guid Id, Guid PaymentId, string Note, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record ListPaymentCorrectionsQuery(TenantId TenantId, Guid TabId);

public sealed class RequestPaymentCorrectionHandler(ITabRepository tabs, IPaymentCorrectionRepository corrections, IClock clock, IFbUnitOfWork unitOfWork)
    : ICommandHandler<RequestPaymentCorrectionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestPaymentCorrectionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tab = await tabs.Get(command.TenantId, command.TabId, ct);
        if (tab is null)
        {
            return FbErrors.TabNotFound;
        }

        if (await corrections.Get(command.TenantId, command.RequestId, ct) is { } existing)
        {
            return existing.TabId == command.TabId && existing.PaymentId == command.PaymentId ? existing.Id : FbErrors.DuplicateRequestMismatch;
        }

        var request = PaymentCorrection.Request(command.RequestId, tab, command.PaymentId, command.Note, command.Audit, clock.UtcNow);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await corrections.HasActiveFor(command.TenantId, command.PaymentId, ct))
        {
            return FbErrors.CorrectionExists;
        }

        corrections.Add(request.Value);
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

/// <summary>Başka bir kullanıcı karar verir. Onayda ters kayıt etkin olur: comp hakkı geri açılır, muhasebeye negatif gerçek gider (olay Commit'te yazılır).</summary>
public sealed class DecidePaymentCorrectionHandler(IPaymentCorrectionRepository corrections, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<DecidePaymentCorrectionCommand>
{
    public async Task<Result> Handle(DecidePaymentCorrectionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var correction = await corrections.Get(command.TenantId, command.RequestId, ct);
        if (correction is null || correction.TabId != command.TabId)
        {
            return FbErrors.CorrectionNotFound;
        }

        var decided = correction.Decide(command.Approve, command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        corrections.SaveDecision(correction);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class ListPaymentCorrectionsHandler(IPaymentCorrectionRepository corrections) : IQueryHandler<ListPaymentCorrectionsQuery, IReadOnlyList<PaymentCorrectionView>>
{
    public async Task<IReadOnlyList<PaymentCorrectionView>> Handle(ListPaymentCorrectionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await corrections.ListForTab(query.TenantId, query.TabId, ct))
            .Select(c => new PaymentCorrectionView(c.Id, c.PaymentId, c.Note, c.Decision.Status.ToString(), c.Decision.RequestedBy.Value, c.Decision.DecidedBy?.Value)).ToList();
    }
}
