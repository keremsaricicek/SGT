using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.FrontOffice;

/// <summary>KeyId idempotency anahtarıdır. Kart, girişli konaklamanın odası için; geçerlilik şimdi → çıkış günü saat 12:00 (yerel).</summary>
public sealed record IssueKeyCommand(TenantId TenantId, Guid ReservationId, Guid KeyId, AuditContext Audit);

public sealed class IssueKeyHandler(
    IReservationRepository reservations, IRoomRepository rooms, IRoomKeyRepository keys, IDoorLockAdapter doorLock, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<IssueKeyCommand, Guid>
{
    public async Task<Result<Guid>> Handle(IssueKeyCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await keys.Get(command.TenantId, command.KeyId, ct) is { } existing)
        {
            return existing.ReservationId == command.ReservationId ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var stay = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (stay is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (stay.Status != ReservationStatus.CheckedIn || stay.RoomId is not { } roomId)
        {
            return HotelErrors.KeyInvalid;
        }

        var room = await rooms.Get(command.TenantId, roomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        var active = (await keys.ListByReservation(command.TenantId, stay.Id, ct)).Count(k => k.Status == RoomKeyStatus.Active);
        var now = clock.UtcNow;
        var validTo = BusinessDay.For(stay.Departure).Start.AddHours(12);
        if (validTo <= now)
        {
            validTo = now.AddHours(12);
        }

        // Cihaz çağrısı kayıttan önce yapılır; cihaz reddederse hiçbir kayıt yazılmaz.
        if (active >= RoomKey.MaxActivePerStay)
        {
            return HotelErrors.KeyInvalid;
        }

        var issued = await doorLock.IssueKey(command.TenantId, room.Number, now, validTo, ct);
        if (issued.IsFailure)
        {
            return issued.Error;
        }

        var key = RoomKey.Issue(command.KeyId, command.TenantId, stay, issued.Value, now, validTo, active, command.Audit, now);
        if (key.IsFailure)
        {
            await doorLock.CancelKey(command.TenantId, issued.Value, ct);
            return key.Error;
        }

        keys.Add(key.Value);
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch
        {
            await doorLock.CancelKey(command.TenantId, issued.Value, CancellationToken.None);
            throw;
        }

        return key.Value.Id;
    }
}

public sealed record CancelKeyCommand(TenantId TenantId, Guid KeyId, AuditContext Audit);

public sealed class CancelKeyHandler(IRoomKeyRepository keys, IDoorLockAdapter doorLock, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<CancelKeyCommand>
{
    public async Task<Result> Handle(CancelKeyCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var key = await keys.Get(command.TenantId, command.KeyId, ct);
        if (key is null)
        {
            return HotelErrors.KeyNotFound;
        }

        if (key.Status == RoomKeyStatus.Cancelled)
        {
            return Result.Success();
        }

        var device = await doorLock.CancelKey(command.TenantId, key.VendorRef, ct);
        if (device.IsFailure)
        {
            return HotelErrors.KeyDeviceFailed;
        }

        key.Cancel(true, command.Audit, clock.UtcNow);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Çıkışta konaklamanın tüm etkin kartlarını iptal eder (CheckOutHandler çağırır). Cihaz erişilemese de çıkış engellenmez; iptal denetime "elle kontrol" diye yazılır.</summary>
public sealed class StayKeyCanceller(IRoomKeyRepository keys, IDoorLockAdapter doorLock)
{
    public async Task CancelAll(TenantId tenantId, Guid reservationId, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        foreach (var key in (await keys.ListByReservation(tenantId, reservationId, ct)).Where(k => k.Status == RoomKeyStatus.Active))
        {
            var device = await doorLock.CancelKey(tenantId, key.VendorRef, ct);
            key.Cancel(device.IsSuccess, audit, at);
        }
    }
}

/// <summary>Oda değişiminde (Spec 069/071): eski odanın tüm etkin kartları iptal edilir, yeni oda için yeni kart basılır. Anahtar kimliği (konaklama, eski oda, yeni oda)'dan türetilir; tekrar çağrı çift kart basmaz.</summary>
public sealed class StayKeyReplacer(StayKeyCanceller canceller, IRoomKeyRepository keys, IDoorLockAdapter doorLock)
{
    public static Guid ReplacementKeyId(Guid reservationId, Guid fromRoomId, Guid toRoomId)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"hotel.key.move:{reservationId:N}:{fromRoomId:N}:{toRoomId:N}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Commit başarısız olursa cihazda basılmış yeni kartı geri alır (takipsiz fiziksel kart kalmaz).</summary>
    public Task Undo(TenantId tenantId, string? vendorRef, CancellationToken ct) => vendorRef is null ? Task.CompletedTask : doorLock.CancelKey(tenantId, vendorRef, ct);

    /// <summary>Yeni kartın cihaz referansını döndürür (yoksa null). Çağıran, commit başarısız olursa Undo çağırır.</summary>
    public async Task<string?> Replace(TenantId tenantId, Reservation stay, Guid fromRoomId, string newRoomNumber, AuditContext audit, DateTimeOffset at, CancellationToken ct)
    {
        var active = (await keys.ListByReservation(tenantId, stay.Id, ct)).Where(k => k.Status == RoomKeyStatus.Active).ToList();
        if (active.Count == 0)
        {
            return null;
        }

        var validTo = active.Max(k => k.ValidTo);
        await canceller.CancelAll(tenantId, stay.Id, audit, at, ct);
        var newKeyId = ReplacementKeyId(stay.Id, fromRoomId, stay.RoomId ?? Guid.Empty);
        if (await keys.Get(tenantId, newKeyId, ct) is not null)
        {
            return null;
        }

        var issued = await doorLock.IssueKey(tenantId, newRoomNumber, at, validTo, ct);
        if (issued.IsFailure)
        {
            return null; // Cihaz yanıt vermedi: eski kartlar iptal, yeni kart resepsiyonda elle basılır.
        }

        var key = RoomKey.Issue(newKeyId, tenantId, stay, issued.Value, at, validTo, 0, audit, at);
        if (key.IsFailure)
        {
            await doorLock.CancelKey(tenantId, issued.Value, ct);
            return null;
        }

        keys.Add(key.Value);
        return issued.Value;
    }
}

public sealed record ListKeysQuery(TenantId TenantId, Guid ReservationId);

public sealed record RoomKeyView(Guid Id, Guid RoomId, string Status, DateTimeOffset ValidFrom, DateTimeOffset ValidTo, DateTimeOffset IssuedAt, DateTimeOffset? CancelledAt);

public sealed class ListKeysHandler(IRoomKeyRepository keys) : IQueryHandler<ListKeysQuery, IReadOnlyList<RoomKeyView>>
{
    public async Task<IReadOnlyList<RoomKeyView>> Handle(ListKeysQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await keys.ListByReservation(query.TenantId, query.ReservationId, ct)).OrderBy(k => k.IssuedAt)
            .Select(k => new RoomKeyView(k.Id, k.RoomId, k.Status.ToString(), k.ValidFrom, k.ValidTo, k.IssuedAt, k.CancelledAt)).ToList();
    }
}
