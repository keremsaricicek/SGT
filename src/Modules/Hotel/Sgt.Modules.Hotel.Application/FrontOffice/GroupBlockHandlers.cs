using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Folios;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Application.Reservations;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.FrontOffice;

public sealed record BlockLineInput(Guid RoomTypeId, int Rooms, decimal NightlyRate);

/// <summary>BlockId idempotency anahtarıdır; aynı zamanda ana (master) folionun kimliğidir. Fiyat KDV dahil (brüt) gecelik, oda tipinin para biriminde.</summary>
public sealed record DefineGroupBlockCommand(
    TenantId TenantId, Guid BlockId, string Code, string Name, DateOnly Arrival, DateOnly Departure, DateOnly CutOffDate, string Currency, IReadOnlyList<BlockLineInput> Lines, AuditContext Audit);

public sealed class DefineGroupBlockHandler(
    IGroupBlockRepository blocks, IRoomTypeRepository types, AvailabilityGuard guard, IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DefineGroupBlockCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineGroupBlockCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var lines = (command.Lines ?? []).Select(l => new BlockLine(l.RoomTypeId, l.Rooms, l.NightlyRate)).ToList();
        var currency = (command.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (await blocks.Get(command.TenantId, command.BlockId, ct) is { } existing)
        {
            return existing.Matches(command.Code, command.Arrival, command.Departure, command.CutOffDate, currency, lines) ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var currencies = new Dictionary<Guid, string>();
        foreach (var line in lines)
        {
            if (await types.Get(command.TenantId, line.RoomTypeId, ct) is not { Active: true } type)
            {
                return HotelErrors.RoomTypeNotFound;
            }

            currencies[type.Id] = type.NightlyRate.Currency;
        }

        var now = clock.UtcNow;
        var created = GroupBlock.Create(
            command.BlockId, command.TenantId, command.Code, command.Name, command.Arrival, command.Departure, command.CutOffDate, currency, lines, currencies, clock.LocalToday(), command.Audit, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (await blocks.CodeExists(command.TenantId, created.Value.Code, ct))
        {
            return HotelErrors.CodeTaken;
        }

        // Blok odaları ayırır: her satır için o tarihlerde yeterli boş oda olmalı (bu bloğun kendisi henüz sayılmaz).
        foreach (var line in lines)
        {
            var available = await guard.Ensure(command.TenantId, line.RoomTypeId, command.Arrival, command.Departure, null, ct, null, line.Rooms);
            if (available.IsFailure)
            {
                return available.Error;
            }
        }

        blocks.Add(created.Value);
        folios.Add(Folio.Open(created.Value.Id, command.TenantId, currency, command.Audit, now, created.Value.Id, 1, "Grup ana folio"));
        await unitOfWork.Commit(ct);
        return created.Value.Id;
    }
}

/// <summary>ReservationId idempotency anahtarıdır. Oda, blok fiyatından ve blok kotasından alınır; kesinti tarihinden sonra alınamaz.</summary>
public sealed record PickupBlockRoomCommand(TenantId TenantId, Guid BlockId, Guid ReservationId, Guid RoomTypeId, int Adults, Guid? GuestId, AuditContext Audit);

public sealed class PickupBlockRoomHandler(
    IGroupBlockRepository blocks, IReservationRepository reservations, IRoomTypeRepository types, IGuestRepository guests, IFrontOfficeRepository office, AvailabilityGuard guard, IClock clock,
    IHotelUnitOfWork unitOfWork)
    : ICommandHandler<PickupBlockRoomCommand, Guid>
{
    public async Task<Result<Guid>> Handle(PickupBlockRoomCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var block = await blocks.Get(command.TenantId, command.BlockId, ct);
        if (block is null)
        {
            return HotelErrors.BlockNotFound;
        }

        if (await reservations.Get(command.TenantId, command.ReservationId, ct) is { } existing)
        {
            var links = await office.LinksOf(command.TenantId, existing.Id, ct);
            return links.Any(l => l.Kind == LinkKind.Block && l.RelatedId == block.Id)
                && existing.Matches(command.RoomTypeId, block.Arrival, block.Departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null)
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        var today = clock.LocalToday();
        if (block.Status != GroupBlockStatus.Active)
        {
            return HotelErrors.BlockNotActive;
        }

        if (today > block.CutOffDate)
        {
            return HotelErrors.BlockCutOffPassed;
        }

        var quote = block.QuoteFor(command.RoomTypeId);
        if (quote.IsFailure)
        {
            return quote.Error;
        }

        var line = block.LineFor(command.RoomTypeId)!;
        if (await blocks.PickedUp(command.TenantId, block.Id, command.RoomTypeId, ct) >= line.Rooms)
        {
            return HotelErrors.BlockLineFull;
        }

        var type = await types.Get(command.TenantId, command.RoomTypeId, ct);
        if (type is null)
        {
            return HotelErrors.RoomTypeNotFound;
        }

        if (command.GuestId is { } guestId && await guests.Get(command.TenantId, guestId, ct) is null)
        {
            return HotelErrors.GuestNotFound;
        }

        var now = clock.UtcNow;
        var created = Reservation.Request(
            command.ReservationId, command.TenantId, type, block.Arrival, block.Departure, command.Adults, ReservationSource.FrontDesk, command.GuestId, null, today, command.Audit, now, quote.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        // Bloğun kendi payı bu satışı engellemez (ownBlockId); diğer blokların tutuğu odalar sayılır.
        var available = await guard.Ensure(command.TenantId, type.Id, block.Arrival, block.Departure, null, ct, block.Id);
        if (available.IsFailure)
        {
            return available.Error;
        }

        reservations.Add(created.Value);
        office.AddLink(command.TenantId, new ReservationLink(created.Value.Id, LinkKind.Block, block.Id, command.Audit, now));
        await unitOfWork.Commit(ct);
        return created.Value.Id;
    }
}

/// <summary>TransferId idempotency anahtarıdır. Üyenin folio kalemi blok ana folioya aktarılır (Spec 062 aktarım kuralları; tek işlemde, gelir orijinalde tanınmıştır).</summary>
public sealed record TransferToGroupMasterCommand(TenantId TenantId, Guid BlockId, Guid ReservationId, Guid EntryId, Guid TransferId, Guid? FolioId, AuditContext Audit);

public sealed class TransferToGroupMasterHandler(
    IGroupBlockRepository blocks, IFrontOfficeRepository office, IFolioRepository folios, ICommandHandler<TransferChargeCommand> transfer) : ICommandHandler<TransferToGroupMasterCommand>
{
    public async Task<Result> Handle(TransferToGroupMasterCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await blocks.Get(command.TenantId, command.BlockId, ct) is null)
        {
            return HotelErrors.BlockNotFound;
        }

        var link = (await office.LinksOf(command.TenantId, command.ReservationId, ct)).FirstOrDefault(l => l.Kind == LinkKind.Block && l.RelatedId == command.BlockId);
        if (link is null)
        {
            return HotelErrors.NotInBlock;
        }

        // Kaynak folio bu rezervasyona ait olmalı (başka konaklamanın foliosundan aktarım yapılamaz).
        var source = command.FolioId ?? command.ReservationId;
        if (!(await folios.ListByReservation(command.TenantId, command.ReservationId, ct)).Any(f => f.Id == source))
        {
            return HotelErrors.FolioNotFound;
        }

        return await transfer.Handle(new TransferChargeCommand(command.TenantId, source, command.EntryId, command.BlockId, command.TransferId, command.Audit), ct);
    }
}

/// <summary>PaymentId idempotency anahtarıdır. Method: Cash, Card, BankTransfer. Tutar blok para biriminde; ana folio bakiyesini aşamaz (depozito hariç).</summary>
public sealed record TakeGroupPaymentCommand(TenantId TenantId, Guid BlockId, Guid PaymentId, string Method, decimal Amount, bool IsDeposit, AuditContext Audit);

public sealed class TakeGroupPaymentHandler(IGroupBlockRepository blocks, IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<TakeGroupPaymentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(TakeGroupPaymentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await blocks.Get(command.TenantId, command.BlockId, ct) is null)
        {
            return HotelErrors.BlockNotFound;
        }

        var master = await folios.Get(command.TenantId, command.BlockId, ct);
        if (master is null)
        {
            return HotelErrors.BlockNotFound;
        }

        if (!Enum.TryParse<FolioEntryKind>(command.Method, true, out var method) || method is FolioEntryKind.Comp or FolioEntryKind.CityLedger)
        {
            return HotelErrors.InvalidEntryKind;
        }

        if (master.FindEntry(command.PaymentId) is { } existing)
        {
            return !existing.IsReversal && existing.Kind == method && existing.Amount.Amount == command.Amount && existing.IsDeposit == command.IsDeposit ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var taken = master.TakePayment(command.PaymentId, method, Money.Of(command.Amount, master.Currency), command.IsDeposit, null, null, null, command.Audit, clock.UtcNow);
        if (taken.IsFailure)
        {
            return taken.Error;
        }

        await unitOfWork.Commit(ct);
        return taken.Value.Id;
    }
}

public sealed record CloseGroupBlockCommand(TenantId TenantId, Guid BlockId, bool Cancel, AuditContext Audit);

/// <summary>Bloğu kapatır (Cancel=true: iptal). Etkin üye rezervasyon varken kapatılmaz; ana folio bakiyesi sıfır olmalı ve folio kapanır.</summary>
public sealed class CloseGroupBlockHandler(IGroupBlockRepository blocks, IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<CloseGroupBlockCommand>
{
    public async Task<Result> Handle(CloseGroupBlockCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var block = await blocks.Get(command.TenantId, command.BlockId, ct);
        if (block is null)
        {
            return HotelErrors.BlockNotFound;
        }

        var master = await folios.Get(command.TenantId, block.Id, ct);
        if (block.Status == GroupBlockStatus.Cancelled && master is { IsOpen: false })
        {
            return Result.Success();
        }

        if (await blocks.ActiveMembers(command.TenantId, block.Id, ct) > 0)
        {
            return HotelErrors.BlockNotActive;
        }

        var now = clock.UtcNow;
        if (master is { IsOpen: true })
        {
            var closed = master.Close(command.Audit, now);
            if (closed.IsFailure)
            {
                return closed;
            }
        }

        block.Cancel(command.Audit, now);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListGroupBlocksQuery(TenantId TenantId);

public sealed record BlockLineView(Guid RoomTypeId, int Rooms, decimal NightlyRate, int PickedUp);

public sealed record GroupBlockView(
    Guid Id, string Code, string Name, DateOnly Arrival, DateOnly Departure, DateOnly CutOffDate, string Currency, string Status, decimal MasterBalance, IReadOnlyList<BlockLineView> Lines);

public sealed class ListGroupBlocksHandler(IGroupBlockRepository blocks, IFolioRepository folios) : IQueryHandler<ListGroupBlocksQuery, IReadOnlyList<GroupBlockView>>
{
    public async Task<IReadOnlyList<GroupBlockView>> Handle(ListGroupBlocksQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var result = new List<GroupBlockView>();
        foreach (var b in await blocks.List(query.TenantId, ct))
        {
            var lines = new List<BlockLineView>();
            foreach (var l in b.Lines)
            {
                lines.Add(new BlockLineView(l.RoomTypeId, l.Rooms, l.NightlyRate, await blocks.PickedUp(query.TenantId, b.Id, l.RoomTypeId, ct)));
            }

            var master = await folios.Get(query.TenantId, b.Id, ct);
            result.Add(new GroupBlockView(b.Id, b.Code, b.Name, b.Arrival, b.Departure, b.CutOffDate, b.Currency, b.Status.ToString(), master?.Balance ?? 0m, lines));
        }

        return result;
    }
}
