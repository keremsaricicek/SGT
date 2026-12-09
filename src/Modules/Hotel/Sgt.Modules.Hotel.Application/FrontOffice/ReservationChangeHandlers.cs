using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Application.Pricing;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.FrontOffice;

/// <summary>Garanti kuralını koyar (Spec 068). Kind: None, Deposit, Card, Company. Kural bir kez konur ve değişmez; aynı istek tekrarı etkisizdir.</summary>
public sealed record SetGuaranteeCommand(TenantId TenantId, Guid ReservationId, string Kind, decimal DepositAmount, AuditContext Audit);

public sealed class SetGuaranteeHandler(IReservationRepository reservations, IFrontOfficeRepository office, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<SetGuaranteeCommand>
{
    public async Task<Result> Handle(SetGuaranteeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (!Enum.TryParse<GuaranteeKind>(command.Kind, true, out var kind))
        {
            return HotelErrors.GuaranteeInvalid;
        }

        var created = ReservationGuarantee.Create(reservation.Id, kind, command.DepositAmount, command.Audit, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (await office.GetGuarantee(command.TenantId, reservation.Id, ct) is { } existing)
        {
            return existing.Kind == kind && existing.DepositAmount == command.DepositAmount ? Result.Success() : HotelErrors.DuplicateRequestMismatch;
        }

        if (reservation.Status is not (ReservationStatus.Requested or ReservationStatus.Approved))
        {
            return HotelErrors.InvalidStatus;
        }

        office.AddGuarantee(command.TenantId, created.Value);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>NewReservationId idempotency anahtarıdır. Garanti verilmezse eski garanti yeni rezervasyona kopyalanır.</summary>
public sealed record ModifyReservationCommand(
    TenantId TenantId, Guid ReservationId, Guid NewReservationId, Guid RoomTypeId, DateOnly Arrival, DateOnly Departure, int Adults, Guid? RatePlanId, AuditContext Audit);

/// <summary>
/// Rezervasyon değiştirme (Spec 068): tarih, oda tipi, kişi sayısı, fiyat planı. Eski kayıt değişmez kalır (iptal olur, "Modified"), yeni rezervasyon güncel fiyatla açılır
/// ve eskiye bağlanır; müsaitlik eski kayıt hariç kontrol edilir. Folioda kayıt (depozito) varsa değiştirilemez.
/// </summary>
public sealed class ModifyReservationHandler(
    IReservationRepository reservations, IRoomTypeRepository types, IFolioRepository folios, IFrontOfficeRepository office, AvailabilityGuard guard, StayPricer pricer, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<ModifyReservationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ModifyReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var old = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (old is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (await reservations.Get(command.TenantId, command.NewReservationId, ct) is { } existing)
        {
            var links = await office.LinksOf(command.TenantId, existing.Id, ct);
            return links.Any(l => l.Kind == LinkKind.ModifiedFrom && l.RelatedId == old.Id)
                && existing.Matches(command.RoomTypeId, command.Arrival, command.Departure, command.Adults, ReservationSource.FrontDesk, old.GuestId, null, command.RatePlanId)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (old.Status != ReservationStatus.Approved || old.Source != ReservationSource.FrontDesk)
        {
            return HotelErrors.ReservationNotModifiable;
        }

        if (await folios.Get(command.TenantId, old.Id, ct) is { Entries.Count: > 0 })
        {
            return HotelErrors.ReservationHasFolioEntries;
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

        var quote = await pricer.Quote(command.TenantId, type, command.RatePlanId, command.Arrival, command.Departure, ct);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        var created = Reservation.Request(
            command.NewReservationId, command.TenantId, type, command.Arrival, command.Departure, command.Adults, ReservationSource.FrontDesk, old.GuestId, null,
            clock.LocalToday(), command.Audit, clock.UtcNow, quote.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var cancelled = old.CancelForModification(created.Value.Id, command.Audit, clock.UtcNow);
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        var available = await guard.Ensure(command.TenantId, type.Id, command.Arrival, command.Departure, old.Id, ct);
        if (available.IsFailure)
        {
            return available.Error;
        }

        reservations.Add(created.Value);
        office.AddLink(command.TenantId, new ReservationLink(created.Value.Id, LinkKind.ModifiedFrom, old.Id, command.Audit, clock.UtcNow));
        if (await office.GetGuarantee(command.TenantId, old.Id, ct) is { } guarantee)
        {
            office.AddGuarantee(command.TenantId, guarantee with { ReservationId = created.Value.Id, Audit = command.Audit, At = clock.UtcNow });
        }

        await unitOfWork.Commit(ct);
        return created.Value.Id;
    }
}

/// <summary>Çoklu oda satırı: ReservationId idempotency anahtarıdır.</summary>
public sealed record RoomRequestLine(Guid ReservationId, Guid RoomTypeId, int Adults, Guid? RatePlanId);

/// <summary>GroupId idempotency anahtarıdır. 2-10 oda; hepsi aynı tarihlerde ve aynı misafir adına; biri yetersizse hiçbiri açılmaz.</summary>
public sealed record CreateMultiRoomCommand(
    TenantId TenantId, Guid GroupId, IReadOnlyList<RoomRequestLine> Rooms, DateOnly Arrival, DateOnly Departure, Guid? GuestId, string? GuaranteeKind, decimal DepositAmount, AuditContext Audit);

public sealed class CreateMultiRoomHandler(
    IReservationRepository reservations, IRoomTypeRepository types, IGuestRepository guests, IFrontOfficeRepository office, AvailabilityGuard guard, StayPricer pricer, IClock clock,
    IHotelUnitOfWork unitOfWork)
    : ICommandHandler<CreateMultiRoomCommand, IReadOnlyList<Guid>>
{
    public const int MinRooms = 2;

    public const int MaxRooms = 10;

    public async Task<Result<IReadOnlyList<Guid>>> Handle(CreateMultiRoomCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var lines = command.Rooms ?? [];
        if (lines.Count is < MinRooms or > MaxRooms || lines.Select(l => l.ReservationId).Distinct().Count() != lines.Count || lines.Any(l => l.ReservationId == Guid.Empty))
        {
            return HotelErrors.GroupRoomsInvalid;
        }

        var members = await office.MembersOf(command.TenantId, LinkKind.MultiRoom, command.GroupId, ct);
        if (members.Count > 0)
        {
            var same = members.Count == lines.Count && members.Order().SequenceEqual(lines.Select(l => l.ReservationId).Order());
            return same ? Result.Success<IReadOnlyList<Guid>>(lines.Select(l => l.ReservationId).ToList()) : HotelErrors.DuplicateRequestMismatch;
        }

        if (command.GuestId is { } guestId && await guests.Get(command.TenantId, guestId, ct) is null)
        {
            return HotelErrors.GuestNotFound;
        }

        GuaranteeKind guaranteeKind = GuaranteeKind.None;
        if (!string.IsNullOrWhiteSpace(command.GuaranteeKind) && !Enum.TryParse(command.GuaranteeKind, true, out guaranteeKind))
        {
            return HotelErrors.GuaranteeInvalid;
        }

        var created = new List<Reservation>();
        var now = clock.UtcNow;
        foreach (var line in lines)
        {
            if (await reservations.Get(command.TenantId, line.ReservationId, ct) is not null)
            {
                return HotelErrors.DuplicateRequestMismatch;
            }

            var type = await types.Get(command.TenantId, line.RoomTypeId, ct);
            if (type is null)
            {
                return HotelErrors.RoomTypeNotFound;
            }

            if (!type.Active)
            {
                return HotelErrors.RoomTypeInactive;
            }

            var quote = await pricer.Quote(command.TenantId, type, line.RatePlanId, command.Arrival, command.Departure, ct);
            if (quote.IsFailure)
            {
                return quote.Error;
            }

            var reservation = Reservation.Request(
                line.ReservationId, command.TenantId, type, command.Arrival, command.Departure, line.Adults, ReservationSource.FrontDesk, command.GuestId, null, clock.LocalToday(),
                command.Audit, now, quote.Value);
            if (reservation.IsFailure)
            {
                return reservation.Error;
            }

            if (guaranteeKind != GuaranteeKind.None && ReservationGuarantee.Create(line.ReservationId, guaranteeKind, command.DepositAmount, command.Audit, now).IsFailure)
            {
                return HotelErrors.GuaranteeInvalid;
            }

            created.Add(reservation.Value);
        }

        foreach (var typeGroup in created.GroupBy(r => r.RoomTypeId))
        {
            var available = await guard.Ensure(command.TenantId, typeGroup.Key, command.Arrival, command.Departure, null, ct, null, typeGroup.Count());
            if (available.IsFailure)
            {
                return available.Error;
            }
        }

        foreach (var reservation in created)
        {
            reservations.Add(reservation);
        }

        foreach (var reservation in created)
        {
            office.AddLink(command.TenantId, new ReservationLink(reservation.Id, LinkKind.MultiRoom, command.GroupId, command.Audit, now));
            if (guaranteeKind != GuaranteeKind.None)
            {
                office.AddGuarantee(command.TenantId, ReservationGuarantee.Create(reservation.Id, guaranteeKind, command.DepositAmount, command.Audit, now).Value);
            }
        }

        await unitOfWork.Commit(ct);
        return created.Select(r => r.Id).ToList();
    }
}

public sealed record GetReservationLinksQuery(TenantId TenantId, Guid ReservationId);

public sealed record ReservationLinkView(string Kind, Guid RelatedId);

public sealed record ReservationExtrasView(string GuaranteeKind, decimal DepositAmount, decimal DepositPaid, IReadOnlyList<ReservationLinkView> Links);

/// <summary>Rezervasyonun garanti kuralı, alınan depozito ve bağları (değiştirme/çoklu oda/blok/paket).</summary>
public sealed class GetReservationExtrasHandler(IReservationRepository reservations, IFrontOfficeRepository office, IFolioRepository folios)
    : IQueryHandler<GetReservationLinksQuery, Result<ReservationExtrasView>>
{
    public async Task<Result<ReservationExtrasView>> Handle(GetReservationLinksQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await reservations.Get(query.TenantId, query.ReservationId, ct) is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        var guarantee = await office.GetGuarantee(query.TenantId, query.ReservationId, ct);
        var paid = (await folios.Get(query.TenantId, query.ReservationId, ct))?.DepositTotal ?? 0m;
        var links = await office.LinksOf(query.TenantId, query.ReservationId, ct);
        return new ReservationExtrasView(
            (guarantee?.Kind ?? GuaranteeKind.None).ToString(), guarantee?.DepositAmount ?? 0m, paid, links.Select(l => new ReservationLinkView(l.Kind.ToString(), l.RelatedId)).ToList());
    }
}
