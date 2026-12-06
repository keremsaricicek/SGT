using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.FoodBeverage.Contracts;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.Hotel.Application.Casino;

/// <summary>Misafiri casino oyuncusuna bağlar (Spec 044 KK1). Belge eşleşmesi şart; oyuncu tenant içinde en çok bir misafire bağlıdır. Bağ denetime düşer (Guest GuestPlayerLinked).</summary>
public sealed record LinkGuestPlayerCommand(TenantId TenantId, Guid GuestId, Guid PlayerId, AuditContext Audit);

public sealed class LinkGuestPlayerHandler(IGuestRepository guests, IPlayerStatusQuery players, IPlayerDocumentMatchQuery documents, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<LinkGuestPlayerCommand>
{
    public async Task<Result> Handle(LinkGuestPlayerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var guest = await guests.Get(command.TenantId, command.GuestId, ct);
        if (guest is null)
        {
            return HotelErrors.GuestNotFound;
        }

        if (guest.PlayerId == command.PlayerId)
        {
            return Result.Success();
        }

        if (await players.GetStatus(command.TenantId, command.PlayerId, ct) is null)
        {
            return HotelErrors.PlayerNotFound;
        }

        // Kimlik doğrulama: misafirin belgesi oyuncunun kayıtlı belgesiyle aynı olmalı; başkasının oyuncusuna (ve comp hakkına) bağlanamaz.
        if (!await documents.Matches(command.TenantId, command.PlayerId, guest.DocumentNumber, ct))
        {
            return HotelErrors.PlayerDocumentMismatch;
        }

        if (await guests.FindByPlayer(command.TenantId, command.PlayerId, ct) is { } other && other.Id != guest.Id)
        {
            return HotelErrors.PlayerAlreadyLinked;
        }

        var linked = guest.LinkPlayer(command.PlayerId, command.Audit, clock.UtcNow);
        if (linked.IsFailure)
        {
            return linked;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Casino host/marketing rezervasyon talebi (Spec 044 KK2). Source: CasinoHost veya Marketing. Talep Requested doğar; farklı kullanıcı onaylar.</summary>
public sealed record RequestCasinoReservationCommand(
    TenantId TenantId, Guid ReservationId, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Adults, Guid PlayerId, string Source, AuditContext Audit);

public sealed class RequestCasinoReservationHandler(
    IReservationRepository reservations, IRoomTypeRepository types, IPlayerStatusQuery players, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<RequestCasinoReservationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestCasinoReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.TryParse<ReservationSource>(command.Source, true, out var source) || source == ReservationSource.FrontDesk)
        {
            return HotelErrors.SourcePlayerRequired;
        }

        if (await reservations.Get(command.TenantId, command.ReservationId, ct) is { } existing)
        {
            return existing.Matches(command.RoomTypeId, command.Arrival, command.Departure, command.Adults, source, null, command.PlayerId)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var type = await types.Get(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (!type.Active)
        {
            return HotelErrors.RoomTypeInactive;
        }

        var status = await players.GetStatus(command.TenantId, command.PlayerId, ct);
        if (status is null)
        {
            return HotelErrors.PlayerNotFound;
        }

        if (status.IsRestricted)
        {
            return HotelErrors.PlayerRestricted;
        }

        var reservation = Reservation.Request(
            command.ReservationId, command.TenantId, type, command.Arrival, command.Departure, command.Adults, source, null, command.PlayerId, clock.LocalToday(), command.Audit,
            clock.UtcNow);
        if (reservation.IsFailure)
        {
            return reservation.Error;
        }

        reservations.Add(reservation.Value);
        await unitOfWork.Commit(ct);
        return reservation.Value.Id;
    }
}

/// <summary>Oda comp hakkı kuralı (Spec 044 KK4): oyuncu var ve kısıtlı değil, kalan hak yeterli; oyuncu başına kilit altında.</summary>
public sealed class RoomCompGuard(IPlayerStatusQuery players, IRoomCompRepository comps) : IRoomCompGuard
{
    public async Task<Result> Check(TenantId tenantId, Guid playerId, Money amount, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(amount);
        var status = await players.GetStatus(tenantId, playerId, ct);
        if (status is null)
        {
            return HotelErrors.PlayerNotFound;
        }

        if (status.IsRestricted)
        {
            return HotelErrors.PlayerRestricted;
        }

        await comps.LockPlayer(tenantId, playerId, ct);
        var remaining = await comps.Remaining(tenantId, playerId, amount.Currency, ct);
        return amount.Amount <= remaining ? Result.Success() : HotelErrors.CompInsufficient;
    }
}

/// <summary>Loyalty oda comp'u etkin oldu (Granted/Approved, Kind=Room) → hak yazılır. Tekrar teslim etkisizdir (PK + inbox).</summary>
public sealed class RoomCompGrantedConsumer(IRoomCompRepository comps, IHotelInbox inbox, IHotelUnitOfWork unitOfWork) : IIntegrationEventHandler<DirectCompChangedV1>
{
    private const string HandlerName = nameof(RoomCompGrantedConsumer);

    public async Task Handle(DirectCompChangedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        var currency = (e.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (string.Equals(e.Kind, "Room", StringComparison.OrdinalIgnoreCase) && e.Change is "Granted" or "Approved"
            && SupportedCurrencies.IsSupported(currency) && HotelRules.IsAmount(e.Amount) && e.Amount < 1_000_000_000_000_000m
            && !await comps.Exists(e.TenantId, e.CompId, ct))
        {
            comps.Add(new RoomCompGrant(e.TenantId, e.CompId, e.PlayerId, Money.Of(e.Amount, currency), e.OccurredAt));
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }
}

/// <summary>
/// F&amp;B oda hesabı isteği (Spec 044 KK5): oda numarası Giriş yapmış konaklamayla eşleşirse folioya FoodBeverage kalemi (anahtar: F&amp;B ödeme kimliği);
/// eşleşme, folio veya kur sorunu varsa kayıt kaybolmaz, "eşleşmeyen" olarak bekler.
/// </summary>
public sealed class FbRoomChargeConsumer(
    IReservationRepository reservations, FolioAccess access, IFolioRepository folios, CurrencyConverter converter, IUnmatchedChargeRepository unmatched, IHotelInbox inbox,
    IClock clock, IHotelUnitOfWork unitOfWork) : IIntegrationEventHandler<FbRoomChargeRequestedV1>
{
    private const string HandlerName = nameof(FbRoomChargeConsumer);

    public async Task Handle(FbRoomChargeRequestedV1 integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        if (await inbox.AlreadyProcessed(e.EventId, HandlerName, ct))
        {
            return;
        }

        if (await unmatched.Get(e.TenantId, e.PaymentId, ct) is null && await folios.FolioOfSource(e.TenantId, e.PaymentId, ct) is null)
        {
            await Process(e, ct);
        }

        inbox.MarkProcessed(e.EventId, HandlerName);
        await unitOfWork.Commit(ct);
    }

    private async Task Process(FbRoomChargeRequestedV1 e, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var currency = (e.Currency ?? string.Empty).Trim().ToUpperInvariant();
        var valid = SupportedCurrencies.IsSupported(currency) && HotelRules.IsAmount(e.Amount) && e.Amount < 1_000_000_000_000_000m;
        if (!valid)
        {
            unmatched.Add(UnmatchedRoomCharge.Receive(e.PaymentId, e.TenantId, e.TabId, e.RoomReference, currency, e.Amount, "Invalid", e.Audit, now));
            return;
        }

        var reason = await TryPost(e.TenantId, e.PaymentId, e.TabId, e.RoomReference, Money.Of(e.Amount, currency), e.Audit, now, ct);
        if (reason is not null)
        {
            unmatched.Add(UnmatchedRoomCharge.Receive(e.PaymentId, e.TenantId, e.TabId, e.RoomReference, currency, e.Amount, reason, e.Audit, now));
        }
    }

    /// <summary>Başarıda null; aksi halde eşleşmeme nedeni.</summary>
    private async Task<string?> TryPost(
        TenantId tenantId, Guid paymentId, Guid tabId, string roomReference, Money amount, AuditContext audit, DateTimeOffset now, CancellationToken ct)
    {
        var reservation = await reservations.InHouseByRoomNumber(tenantId, roomReference, ct);
        if (reservation is null || reservation.Status != ReservationStatus.CheckedIn)
        {
            return "NoStay";
        }

        var folio = await access.GetOrOpen(tenantId, reservation, audit, ct);
        if (!folio.IsOpen)
        {
            return "FolioClosed";
        }

        var converted = await converter.ToFolio(tenantId, amount, folio.Currency, ct);
        if (converted.IsFailure)
        {
            return "RateMissing";
        }

        var entry = folio.PostCharge(
            paymentId, FolioEntryKind.FoodBeverage, converted.Value.Folio, 0m, $"F&B adisyon {tabId.ToString("N")[..8]}", null, paymentId, converted.Value.Original, converted.Value.Rate, audit, now);
        return entry.IsFailure ? "FolioClosed" : null;
    }
}

public sealed record AssignUnmatchedCommand(TenantId TenantId, Guid PaymentId, Guid ReservationId, AuditContext Audit);

public sealed class AssignUnmatchedHandler(
    IUnmatchedChargeRepository unmatched, IReservationRepository reservations, FolioAccess access, CurrencyConverter converter, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<AssignUnmatchedCommand>
{
    public async Task<Result> Handle(AssignUnmatchedCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var charge = await unmatched.Get(command.TenantId, command.PaymentId, ct);
        if (charge is null)
        {
            return HotelErrors.UnmatchedNotFound;
        }

        if (charge.Status == UnmatchedStatus.Assigned && charge.AssignedReservationId == command.ReservationId)
        {
            return Result.Success();
        }

        if (charge.Status != UnmatchedStatus.Pending)
        {
            return HotelErrors.UnmatchedStatus;
        }

        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Status != ReservationStatus.CheckedIn)
        {
            return HotelErrors.StayNotInHouse;
        }

        var folio = await access.GetOrOpen(command.TenantId, reservation, command.Audit, ct);
        var converted = await converter.ToFolio(command.TenantId, Money.Of(charge.Amount, charge.Currency), folio.Currency, ct);
        if (converted.IsFailure)
        {
            return converted.Error;
        }

        var now = clock.UtcNow;
        var entry = folio.PostCharge(
            charge.Id, FolioEntryKind.FoodBeverage, converted.Value.Folio, 0m, $"F&B adisyon {charge.TabId.ToString("N")[..8]}", null, charge.Id, converted.Value.Original, converted.Value.Rate,
            command.Audit, now);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        var assigned = charge.Assign(reservation.Id, command.Audit, now);
        if (assigned.IsFailure)
        {
            return assigned;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record RejectUnmatchedCommand(TenantId TenantId, Guid PaymentId, string Note, AuditContext Audit);

public sealed class RejectUnmatchedHandler(IUnmatchedChargeRepository unmatched, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<RejectUnmatchedCommand>
{
    public async Task<Result> Handle(RejectUnmatchedCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var charge = await unmatched.Get(command.TenantId, command.PaymentId, ct);
        if (charge is null)
        {
            return HotelErrors.UnmatchedNotFound;
        }

        var rejected = charge.Reject(command.Note, command.Audit, clock.UtcNow);
        if (rejected.IsFailure)
        {
            return rejected;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record UnmatchedChargeView(Guid PaymentId, Guid TabId, string RoomReference, string Currency, decimal Amount, string Reason, string Status, Guid? AssignedReservationId, DateTimeOffset ReceivedAt);

public sealed record UnmatchedChargePage(IReadOnlyList<UnmatchedChargeView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed record ListUnmatchedQuery(TenantId TenantId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed class ListUnmatchedHandler(IUnmatchedChargeRepository unmatched) : IQueryHandler<ListUnmatchedQuery, UnmatchedChargePage>
{
    public async Task<UnmatchedChargePage> Handle(ListUnmatchedQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, 100);
        UnmatchedStatus? status = Enum.TryParse<UnmatchedStatus>(query.Status, true, out var s) ? s : null;
        var rows = await unmatched.List(query.TenantId, status, query.BeforeAt, query.BeforeId, take, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new UnmatchedChargePage(
            page.Select(c => new UnmatchedChargeView(c.Id, c.TabId, c.RoomReference, c.Currency, c.Amount, c.Reason, c.Status.ToString(), c.AssignedReservationId, c.ReceivedAt)).ToList(),
            more ? page[^1].ReceivedAt : null, more ? page[^1].Id : null);
    }
}
