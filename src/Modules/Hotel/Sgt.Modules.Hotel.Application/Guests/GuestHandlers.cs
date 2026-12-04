using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Guests;

/// <summary>GuestId istemci idempotency anahtarıdır. Belge numarası ve telefon kişisel veridir.</summary>
public sealed record RegisterGuestCommand(
    TenantId TenantId, Guid GuestId, string FirstName, string LastName, string Nationality, DateOnly? BirthDate, string DocumentType, string DocumentNumber, string? Phone, AuditContext Audit);

public sealed class RegisterGuestHandler(IGuestRepository guests, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<RegisterGuestCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RegisterGuestCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await guests.Get(command.TenantId, command.GuestId, ct) is { } existing)
        {
            return existing.Matches(command.FirstName, command.LastName, command.Nationality, command.BirthDate, command.DocumentType, command.DocumentNumber, command.Phone)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var guest = Guest.Register(
            command.GuestId, command.TenantId, command.FirstName, command.LastName, command.Nationality, command.BirthDate, command.DocumentType, command.DocumentNumber, command.Phone,
            clock.LocalToday(), command.Audit, clock.UtcNow);
        if (guest.IsFailure)
        {
            return guest.Error;
        }

        if (await guests.DocumentTaken(command.TenantId, guest.Value.DocumentType, guest.Value.DocumentNumber, ct))
        {
            return HotelErrors.GuestDocumentTaken;
        }

        guests.Add(guest.Value);
        await unitOfWork.Commit(ct);
        return guest.Value.Id;
    }
}

public sealed record SearchGuestsQuery(TenantId TenantId, string Term);

public sealed record GetGuestQuery(TenantId TenantId, Guid GuestId);

/// <summary>Belge numarasının yalnız son 4 hanesi görünür (Spec 041 KK3).</summary>
public sealed record GuestView(Guid Id, string FirstName, string LastName, string Nationality, string DocumentType, string DocumentLast4, Guid? PlayerId);

public static class GuestViews
{
    public static GuestView Of(Guest g) =>
        new(g.Id, g.FirstName, g.LastName, g.Nationality, g.DocumentType.ToString(), g.DocumentNumber.Length <= 4 ? g.DocumentNumber : g.DocumentNumber[^4..], g.PlayerId);
}

public sealed class SearchGuestsHandler(IGuestRepository guests) : IQueryHandler<SearchGuestsQuery, IReadOnlyList<GuestView>>
{
    public async Task<IReadOnlyList<GuestView>> Handle(SearchGuestsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var term = (query.Term ?? string.Empty).Trim();
        return term.Length < 2 ? [] : (await guests.Search(query.TenantId, term, ct)).Select(GuestViews.Of).ToList();
    }
}

public sealed class GetGuestHandler(IGuestRepository guests) : IQueryHandler<GetGuestQuery, GuestView?>
{
    public async Task<GuestView?> Handle(GetGuestQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await guests.Get(query.TenantId, query.GuestId, ct) is { } g ? GuestViews.Of(g) : null;
    }
}
