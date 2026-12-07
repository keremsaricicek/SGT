using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.FrontOffice;

/// <summary>Geceleri folioya yazarken paket bileşenlerini sağlar (Spec 073). Paketsiz rezervasyonda boştur.</summary>
public sealed class PackageNightSupplier(IStayPackageRepository packages)
{
    public static async Task<IReadOnlyList<PackageComponent>?> For(PackageNightSupplier? supplier, TenantId tenantId, Guid reservationId, CancellationToken ct) =>
        supplier is null ? null : (await supplier.Many(tenantId, [reservationId], ct)).GetValueOrDefault(reservationId);

    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<PackageComponent>>> Many(TenantId tenantId, IReadOnlyCollection<Guid> reservationIds, CancellationToken ct) =>
        packages.ComponentsFor(tenantId, reservationIds, ct);
}

public sealed record PackageComponentInput(string Kind, string Description, decimal AmountPerNight, decimal TaxRatePercent);

/// <summary>PackageId idempotency anahtarıdır. Tutarlar KDV dahil (brüt) gecelik; bileşen türü FoodBeverage, Spa, MeetingRoom, Laundry, Other.</summary>
public sealed record DefinePackageCommand(
    TenantId TenantId, Guid PackageId, string Code, string Name, Guid RoomTypeId, decimal RoomAmountPerNight, IReadOnlyList<PackageComponentInput> Components, AuditContext Audit);

public sealed class DefinePackageHandler(IStayPackageRepository packages, IRoomTypeRepository types, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefinePackageCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefinePackageCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var inputs = command.Components ?? [];
        var components = new List<PackageComponent>();
        foreach (var input in inputs)
        {
            if (!Enum.TryParse<FolioEntryKind>(input.Kind, true, out var kind))
            {
                return HotelErrors.PackageInvalid;
            }

            components.Add(new PackageComponent(kind, input.Description, input.AmountPerNight, input.TaxRatePercent));
        }

        if (await packages.Get(command.TenantId, command.PackageId, ct) is { } existing)
        {
            return existing.Matches(command.Code, command.RoomTypeId, command.RoomAmountPerNight, components.Select(c => c with { Description = (c.Description ?? string.Empty).Trim() }).ToList())
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var type = await types.Get(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        var package = StayPackage.Define(command.PackageId, command.TenantId, command.Code, command.Name, type, command.RoomAmountPerNight, components, command.Audit, clock.UtcNow);
        if (package.IsFailure)
        {
            return package.Error;
        }

        if (await packages.CodeExists(command.TenantId, package.Value.Code, ct))
        {
            return HotelErrors.CodeTaken;
        }

        packages.Add(package.Value);
        await unitOfWork.Commit(ct);
        return package.Value.Id;
    }
}

public sealed record DeactivatePackageCommand(TenantId TenantId, Guid PackageId, AuditContext Audit);

public sealed class DeactivatePackageHandler(IStayPackageRepository packages, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DeactivatePackageCommand>
{
    public async Task<Result> Handle(DeactivatePackageCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var package = await packages.Get(command.TenantId, command.PackageId, ct);
        if (package is null)
        {
            return HotelErrors.PackageNotFound;
        }

        package.Deactivate(command.Audit, clock.UtcNow);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListPackagesQuery(TenantId TenantId);

public sealed record PackageComponentView(string Kind, string Description, decimal AmountPerNight, decimal TaxRatePercent);

public sealed record PackageView(
    Guid Id, string Code, string Name, Guid RoomTypeId, string Currency, decimal RoomAmountPerNight, decimal TotalPerNight, bool Active, IReadOnlyList<PackageComponentView> Components);

public sealed class ListPackagesHandler(IStayPackageRepository packages) : IQueryHandler<ListPackagesQuery, IReadOnlyList<PackageView>>
{
    public async Task<IReadOnlyList<PackageView>> Handle(ListPackagesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await packages.List(query.TenantId, ct)).Select(p => new PackageView(
            p.Id, p.Code, p.Name, p.RoomTypeId, p.Currency, p.RoomAmountPerNight, p.TotalPerNight, p.Active,
            p.Components.Select(c => new PackageComponentView(c.Kind.ToString(), c.Description, c.AmountPerNight, c.TaxRatePercent)).ToList())).ToList();
    }
}

/// <summary>ReservationId idempotency anahtarıdır. Fiyat paketten gelir (oda kısmı rezervasyon ücreti; bileşenler geceler yazılırken ayrı kalem olur).</summary>
public sealed record CreatePackageReservationCommand(
    TenantId TenantId, Guid ReservationId, Guid PackageId, DateOnly Arrival, DateOnly Departure, int Adults, Guid? GuestId, AuditContext Audit);

public sealed class CreatePackageReservationHandler(
    IReservationRepository reservations, IRoomTypeRepository types, IStayPackageRepository packages, IGuestRepository guests, IFrontOfficeRepository office, AvailabilityGuard guard, IClock clock,
    IHotelUnitOfWork unitOfWork)
    : ICommandHandler<CreatePackageReservationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePackageReservationCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var package = await packages.Get(command.TenantId, command.PackageId, ct);
        if (package is null)
        {
            return HotelErrors.PackageNotFound;
        }

        if (await reservations.Get(command.TenantId, command.ReservationId, ct) is { } existing)
        {
            var links = await office.LinksOf(command.TenantId, existing.Id, ct);
            return links.Any(l => l.Kind == LinkKind.Package && l.RelatedId == package.Id)
                && existing.Matches(package.RoomTypeId, command.Arrival, command.Departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (!package.Active)
        {
            return HotelErrors.PackageInactive;
        }

        var type = await types.Get(command.TenantId, package.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (!type.Active)
        {
            return HotelErrors.RoomTypeInactive;
        }

        if (type.NightlyRate.Currency != package.Currency)
        {
            return HotelErrors.PackageMismatch;
        }

        if (command.GuestId is { } guestId && await guests.Get(command.TenantId, guestId, ct) is null)
        {
            return HotelErrors.GuestNotFound;
        }

        var nights = command.Departure.DayNumber - command.Arrival.DayNumber;
        if (nights < 1 || nights > Reservation.MaxNights)
        {
            return HotelErrors.InvalidStay;
        }

        var now = clock.UtcNow;
        var created = Reservation.Request(
            command.ReservationId, command.TenantId, type, command.Arrival, command.Departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null, clock.LocalToday(), command.Audit, now,
            package.RoomQuote(command.Arrival, command.Departure));
        if (created.IsFailure)
        {
            return created.Error;
        }

        var available = await guard.Ensure(command.TenantId, type.Id, command.Arrival, command.Departure, null, ct);
        if (available.IsFailure)
        {
            return available.Error;
        }

        reservations.Add(created.Value);
        office.AddLink(command.TenantId, new ReservationLink(created.Value.Id, LinkKind.Package, package.Id, command.Audit, now));
        await unitOfWork.Commit(ct);
        return created.Value.Id;
    }
}
