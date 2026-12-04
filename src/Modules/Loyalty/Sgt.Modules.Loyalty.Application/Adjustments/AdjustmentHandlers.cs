using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Adjustments;

/// <summary>RequestId istemcinin idempotency anahtarıdır.</summary>
public sealed record RequestPointsAdjustmentCommand(TenantId TenantId, Guid RequestId, Guid PlayerId, long Points, string Note, AuditContext Audit);

/// <summary>Elle puan düzeltme isteği (Spec 008 KK5).</summary>
public sealed class RequestPointsAdjustmentHandler(
    IApprovalRequestRepository requests, IPlayerStatusQuery players, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RequestPointsAdjustmentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestPointsAdjustmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await requests.GetAdjustment(command.TenantId, command.RequestId, ct) is { } existing)
        {
            return existing.PlayerId == command.PlayerId && existing.Points == command.Points ? existing.Id : LoyaltyErrors.DuplicateRequestMismatch;
        }

        if (await players.GetStatus(command.TenantId, command.PlayerId, ct) is null)
        {
            return LoyaltyErrors.PlayerNotFound;
        }

        var request = PointsAdjustmentRequest.Create(command.RequestId, command.TenantId, command.PlayerId, command.Points, command.Note, command.Audit, clock.UtcNow);
        if (request.IsFailure)
        {
            return request.Error;
        }

        requests.Add(request.Value);
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

public sealed record DecidePointsAdjustmentCommand(TenantId TenantId, Guid RequestId, bool Approve, AuditContext Audit);

/// <summary>Puan düzeltme onayı/reddi; isteyen kişi karar veremez (Spec 008 KK5).</summary>
public sealed class DecidePointsAdjustmentHandler(
    IApprovalRequestRepository requests, ILoyaltyAccountRepository accounts, ILoyaltyUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecidePointsAdjustmentCommand>
{
    public async Task<Result> Handle(DecidePointsAdjustmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await requests.GetAdjustment(command.TenantId, command.RequestId, ct);
        if (request is null)
        {
            return LoyaltyErrors.RequestNotFound;
        }

        var account = await accounts.Get(command.TenantId, request.PlayerId, ct);
        if (account is null)
        {
            account = LoyaltyAccount.Open(command.TenantId, request.PlayerId);
            accounts.Add(account);
        }

        var result = request.Decide(account, command.Approve, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Status boşsa Pending (onay bekleyenler); "Approved", "Rejected" veya "All" de verilebilir. Geçersiz değer Validation hatasıdır.</summary>
public sealed record ListPointsAdjustmentsQuery(TenantId TenantId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

/// <summary>Text serbest metindir (kişisel/sağlık verisi yazılmaz).</summary>
public sealed record PointsAdjustmentView(
    Guid Id, Guid PlayerId, long Points, string Text, string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

/// <summary>NextBeforeAt/NextBeforeId: sonraki sayfa için imleç; son sayfada null.</summary>
public sealed record PointsAdjustmentPage(IReadOnlyList<PointsAdjustmentView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

/// <summary>Onay bekleyen (veya durumla süzülmüş) puan düzeltme istekleri; sayfalı, kiracı kapsamlı (Spec 008 KK5).</summary>
public sealed class ListPointsAdjustmentsHandler(IAdjustmentReader reader) : IQueryHandler<ListPointsAdjustmentsQuery, Result<PointsAdjustmentPage>>
{
    public const int MaxTake = 100;

    public static readonly Error InvalidStatus = new("Loyalty.InvalidStatusFilter", "Durum Pending, Approved, Rejected veya All olmalıdır.", ErrorKind.Validation);

    public async Task<Result<PointsAdjustmentPage>> Handle(ListPointsAdjustmentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        DecisionStatus? status = DecisionStatus.Pending;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (string.Equals(query.Status, "All", StringComparison.OrdinalIgnoreCase))
            {
                status = null;
            }
            else if (Enum.TryParse<DecisionStatus>(query.Status, true, out var parsed) && Enum.IsDefined(parsed))
            {
                status = parsed;
            }
            else
            {
                return InvalidStatus;
            }
        }

        var take = Math.Clamp(query.Take <= 0 ? 50 : query.Take, 1, MaxTake);
        var rows = await reader.List(query.TenantId, new AdjustmentPageRequest(status, query.BeforeAt, query.BeforeId, take), ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new PointsAdjustmentPage(
            page.Select(r => new PointsAdjustmentView(r.Id, r.PlayerId, r.Points, r.Text, r.Status, r.RequestedAt, r.RequestedBy, r.DecidedBy, r.DecidedAt)).ToList(),
            more ? page[^1].RequestedAt : null,
            more ? page[^1].Id : null);
    }
}
