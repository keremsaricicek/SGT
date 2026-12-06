using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Guests;

/// <summary>RequestId istemci idempotency anahtarıdır (Spec 054 KK1).</summary>
public sealed record RequestGuestAnonymizationCommand(TenantId TenantId, Guid GuestId, Guid RequestId, AuditContext Audit);

public sealed record DecideGuestAnonymizationCommand(TenantId TenantId, Guid GuestId, Guid RequestId, bool Approve, AuditContext Audit);

public sealed record GuestAnonymizationView(Guid Id, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record ListGuestAnonymizationsQuery(TenantId TenantId, Guid GuestId);

public sealed class RequestGuestAnonymizationHandler(IGuestRepository guests, IGuestAnonymizationRepository requests, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<RequestGuestAnonymizationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestGuestAnonymizationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await requests.Get(command.TenantId, command.RequestId, ct) is { } existing)
        {
            return existing.GuestId == command.GuestId ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var guest = await guests.Get(command.TenantId, command.GuestId, ct);
        if (guest is null)
        {
            return HotelErrors.GuestNotFound;
        }

        var request = GuestAnonymization.Request(command.RequestId, guest, command.Audit, clock.UtcNow);
        if (request.IsFailure)
        {
            return request.Error;
        }

        if (await requests.HasPending(command.TenantId, command.GuestId, ct))
        {
            return HotelErrors.AnonymizationExists;
        }

        requests.Add(request.Value);
        await unitOfWork.Commit(ct);
        return request.Value.Id;
    }
}

/// <summary>Başka bir kullanıcı karar verir; onayda misafirin kişisel alanları tek işlemde geri döndürülemez biçimde değişir.</summary>
public sealed class DecideGuestAnonymizationHandler(IGuestRepository guests, IGuestAnonymizationRepository requests, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<DecideGuestAnonymizationCommand>
{
    public async Task<Result> Handle(DecideGuestAnonymizationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await requests.Get(command.TenantId, command.RequestId, ct);
        if (request is null || request.GuestId != command.GuestId)
        {
            return HotelErrors.AnonymizationNotFound;
        }

        var decided = request.Decide(command.Approve, command.Audit, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided;
        }

        if (command.Approve)
        {
            var guest = await guests.Get(command.TenantId, command.GuestId, ct);
            if (guest is null)
            {
                return HotelErrors.GuestNotFound;
            }

            var done = guest.Anonymize(command.Audit, clock.UtcNow);
            if (done.IsFailure)
            {
                return done;
            }
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed class ListGuestAnonymizationsHandler(IGuestAnonymizationRepository requests) : IQueryHandler<ListGuestAnonymizationsQuery, IReadOnlyList<GuestAnonymizationView>>
{
    public async Task<IReadOnlyList<GuestAnonymizationView>> Handle(ListGuestAnonymizationsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await requests.ListForGuest(query.TenantId, query.GuestId, ct))
            .Select(r => new GuestAnonymizationView(r.Id, r.Decision.Status.ToString(), r.Decision.RequestedBy.Value, r.Decision.DecidedBy?.Value)).ToList();
    }
}
