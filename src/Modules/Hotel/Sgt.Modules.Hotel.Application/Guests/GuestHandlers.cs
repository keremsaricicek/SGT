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

/// <summary>Cursor: önceki sayfanın NextCursor değeri (opak). Limit 1–100, varsayılan 50.</summary>
public sealed record SearchGuestsQuery(TenantId TenantId, string Term, string? Cursor = null, int Limit = 50);

/// <summary>Sayfa: HasMore true ise sonuç kesilmiştir ve NextCursor ile devam edilir (sessiz kesme yok).</summary>
public sealed record GuestPage(IReadOnlyList<GuestView> Items, string? NextCursor, bool HasMore);

/// <summary>
/// Profil güncelleme: VipLevel None/Vip/Vvip; Preferences en çok 500, Notes en çok 1000 karakter (boş = temizle). Serbest metinlere kişisel/sağlık verisi YAZILMAZ;
/// depolamada şifrelenir. Aynı değerlerle tekrar etkisizdir; eşzamanlı değişiklik 409.
/// </summary>
public sealed record UpdateGuestProfileCommand(TenantId TenantId, Guid GuestId, string VipLevel, string? Preferences, string? Notes, AuditContext Audit);

public sealed class UpdateGuestProfileHandler(IGuestRepository guests, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<UpdateGuestProfileCommand>
{
    public async Task<Result> Handle(UpdateGuestProfileCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var guest = await guests.Get(command.TenantId, command.GuestId, ct);
        if (guest is null)
        {
            return HotelErrors.GuestNotFound;
        }

        var done = guest.UpdateProfile(command.VipLevel, command.Preferences, command.Notes, command.Audit, clock.UtcNow);
        if (done.IsFailure)
        {
            return done;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetGuestProfileQuery(TenantId TenantId, Guid GuestId);

public sealed record GuestProfileView(Guid GuestId, string VipLevel, string? Preferences, string? Notes);

public sealed class GetGuestProfileHandler(IGuestRepository guests) : IQueryHandler<GetGuestProfileQuery, GuestProfileView?>
{
    public async Task<GuestProfileView?> Handle(GetGuestProfileQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await guests.Get(query.TenantId, query.GuestId, ct) is { } g ? new GuestProfileView(g.Id, g.VipLevel.ToString(), g.Preferences, g.Notes) : null;
    }
}

public sealed record GetGuestQuery(TenantId TenantId, Guid GuestId);

/// <summary>Belge numarasının yalnız son 4 hanesi görünür (Spec 041 KK3).</summary>
public sealed record GuestView(Guid Id, string FirstName, string LastName, string Nationality, string DocumentType, string DocumentLast4, Guid? PlayerId, string VipLevel);

public static class GuestViews
{
    public static GuestView Of(Guest g) =>
        new(g.Id, g.FirstName, g.LastName, g.Nationality, g.DocumentType.ToString(), g.DocumentNumber.Length <= 4 ? g.DocumentNumber : g.DocumentNumber[^4..], g.PlayerId, g.VipLevel.ToString());
}

public sealed class SearchGuestsHandler(IGuestRepository guests) : IQueryHandler<SearchGuestsQuery, Result<GuestPage>>
{
    public const int MaxLimit = 100;

    public async Task<Result<GuestPage>> Handle(SearchGuestsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var term = (query.Term ?? string.Empty).Trim();
        if (term.Length < 2)
        {
            return new GuestPage([], null, false);
        }

        var cursor = GuestCursors.Parse(query.Cursor);
        if (!cursor.Valid)
        {
            return HotelErrors.InvalidCursor;
        }

        var limit = Math.Clamp(query.Limit <= 0 ? 50 : query.Limit, 1, MaxLimit);
        var rows = await guests.Search(query.TenantId, term, cursor.Value, limit + 1, ct);
        var page = rows.Take(limit).ToList();
        var hasMore = rows.Count > limit;
        return new GuestPage(page.Select(GuestViews.Of).ToList(), hasMore ? GuestCursors.Encode(page[^1]) : null, hasMore);
    }
}

/// <summary>İmleç: base64url(soyad \u0001 ad \u0001 kimlik); opak, istemci içeriğine güvenmez (geçersizse hata).</summary>
internal static class GuestCursors
{
    public static string Encode(Guest g) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{g.LastName}\u0001{g.FirstName}\u0001{g.Id}")).Replace('+', '-').Replace('/', '_');

    public static (GuestCursor? Value, bool Valid) Parse(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return (null, true);
        }

        try
        {
            var text = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor.Replace('-', '+').Replace('_', '/')));
            var parts = text.Split('\u0001');
            return parts.Length == 3 && Guid.TryParse(parts[2], out var id) ? (new GuestCursor(parts[0], parts[1], id), true) : (null, false);
        }
        catch (FormatException)
        {
            return (null, false);
        }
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
