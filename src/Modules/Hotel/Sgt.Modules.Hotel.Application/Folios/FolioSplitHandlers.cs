using System.Security.Cryptography;
using System.Text;
using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Folios;

/// <summary>FolioId istemci idempotency anahtarıdır. Label serbest metin (en çok 50): kişisel veri yazılmaz.</summary>
public sealed record OpenSplitFolioCommand(TenantId TenantId, Guid ReservationId, Guid FolioId, string Label, AuditContext Audit);

/// <summary>Folio bölme (Spec 062): konaklamaya en çok 4 pencereye kadar ek folio açar (ör. şirket hesabı). Ana folio (pencere 1) yoksa açılır.</summary>
public sealed class OpenSplitFolioHandler(IReservationRepository reservations, FolioAccess access, IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<OpenSplitFolioCommand, Guid>
{
    public async Task<Result<Guid>> Handle(OpenSplitFolioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var label = (command.Label ?? string.Empty).Trim();
        if (label.Length is 0 or > 50)
        {
            return HotelErrors.FolioLabelInvalid;
        }

        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (await folios.Get(command.TenantId, command.FolioId, ct) is { } existing)
        {
            return existing.ReservationId == reservation.Id && existing.Label == label && existing.Window > 1 ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        if (reservation.Status is not (ReservationStatus.Approved or ReservationStatus.CheckedIn))
        {
            return HotelErrors.StayNotInHouse;
        }

        await access.GetOrOpen(command.TenantId, reservation, command.Audit, ct);
        var all = await folios.ListByReservation(command.TenantId, reservation.Id, ct);
        if (all.Count >= Folio.MaxWindows)
        {
            return HotelErrors.TooManyFolios;
        }

        var window = all.Count == 0 ? 2 : all.Max(f => f.Window) + 1;
        folios.Add(Folio.Open(command.FolioId, command.TenantId, reservation.Currency, command.Audit, clock.UtcNow, reservation.Id, window, label));
        await unitOfWork.Commit(ct);
        return command.FolioId;
    }
}

/// <summary>TransferId istemci idempotency anahtarıdır (çıkış satırının kimliği olur; giriş satırı ondan türetilir).</summary>
public sealed record TransferChargeCommand(TenantId TenantId, Guid FromFolioId, Guid EntryId, Guid ToFolioId, Guid TransferId, AuditContext Audit);

/// <summary>
/// Masraf aktarımı (Spec 062): kalem kaynak folioda ters yönde (ChargeTransferredOut), hedef folioda aynı tutar/tür/vergiyle (ChargeTransferredIn) yazılır; tek işlemde.
/// Muhasebe bunları gelir saymaz (gelir orijinal kalemde tanınmıştır). Hedef açık ve aynı para biriminde olmalıdır.
/// </summary>
public sealed class TransferChargeHandler(IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<TransferChargeCommand>
{
    public static Guid InEntryId(Guid transferId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"hotel.transfer.in:{transferId:N}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    public async Task<Result> Handle(TransferChargeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var from = await folios.Get(command.TenantId, command.FromFolioId, ct);
        if (from is null)
        {
            return HotelErrors.FolioNotFound;
        }

        if (command.ToFolioId == command.FromFolioId)
        {
            return HotelErrors.TransferTargetInvalid;
        }

        var to = await folios.Get(command.TenantId, command.ToFolioId, ct);
        if (to is null)
        {
            return HotelErrors.FolioNotFound;
        }

        if (from.FindEntry(command.TransferId) is { } done)
        {
            return done.ReversesEntryId == command.EntryId && to.FindEntry(InEntryId(command.TransferId)) is not null ? Result.Success() : HotelErrors.DuplicateRequestMismatch;
        }

        if (!to.IsOpen || to.Currency != from.Currency)
        {
            return HotelErrors.TransferTargetInvalid;
        }

        var now = clock.UtcNow;
        var original = from.FindEntry(command.EntryId);
        var outEntry = from.TransferOut(command.TransferId, command.EntryId, command.Audit, now);
        if (outEntry.IsFailure)
        {
            return outEntry.Error;
        }

        var inEntry = to.ReceiveTransfer(InEntryId(command.TransferId), original!, command.Audit, now);
        if (inEntry.IsFailure)
        {
            return inEntry.Error;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListReservationFoliosQuery(TenantId TenantId, Guid ReservationId);

public sealed record FolioSummaryView(Guid Id, int Window, string? Label, string Status, string Currency, decimal Balance);

public sealed class ListReservationFoliosHandler(IFolioRepository folios) : IQueryHandler<ListReservationFoliosQuery, IReadOnlyList<FolioSummaryView>>
{
    public async Task<IReadOnlyList<FolioSummaryView>> Handle(ListReservationFoliosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await folios.ListByReservation(query.TenantId, query.ReservationId, ct)).OrderBy(f => f.Window)
            .Select(f => new FolioSummaryView(f.Id, f.Window, f.Label, f.Status.ToString(), f.Currency, f.Balance)).ToList();
    }
}
