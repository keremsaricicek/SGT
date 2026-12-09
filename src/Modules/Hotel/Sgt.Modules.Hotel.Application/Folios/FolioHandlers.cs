using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.FrontOffice;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.Folios;

/// <summary>EntryId istemci idempotency anahtarıdır. Kind: FoodBeverage, Spa, MeetingRoom, Laundry, Other. Açıklamaya kişisel/sağlık verisi yazılmaz.</summary>
public sealed record PostChargeCommand(TenantId TenantId, Guid ReservationId, Guid EntryId, string Kind, decimal Amount, string Description, AuditContext Audit, Guid? FolioId = null);

/// <summary>Elle kalem (Spec 042 KK1). Vergi: F&amp;B 0 (F&amp;B'de beyan), diğerleri tesis varsayılanı.</summary>
public sealed class PostChargeHandler(IReservationRepository reservations, FolioAccess access, ITaxSettingsRepository tax, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<PostChargeCommand, Guid>
{
    public async Task<Result<Guid>> Handle(PostChargeCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (!Enum.TryParse<FolioEntryKind>(command.Kind, true, out var kind) || !FolioKinds.IsManualCharge(kind))
        {
            return HotelErrors.InvalidEntryKind;
        }

        var resolved = await access.Resolve(command.TenantId, reservation, command.FolioId, command.Audit, ct);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var folio = resolved.Value;
        if (folio.FindEntry(command.EntryId) is { } existing)
        {
            return existing.Kind == kind && existing.Amount.Amount == command.Amount && existing.Description == (command.Description ?? string.Empty).Trim() && !existing.IsReversal
                ? existing.Id
                : HotelErrors.DuplicateRequestMismatch;
        }

        if (reservation.Status != ReservationStatus.CheckedIn)
        {
            return HotelErrors.StayNotInHouse;
        }

        var rate = kind == FolioEntryKind.FoodBeverage ? 0m : await tax.CurrentDefault(command.TenantId, ct);
        var entry = folio.PostCharge(
            command.EntryId, kind, Money.Of(command.Amount, folio.Currency), rate, command.Description, null, null, null, null, command.Audit, clock.UtcNow);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        await unitOfWork.Commit(ct);
        return entry.Value.Id;
    }
}

public sealed record PostNightsCommand(TenantId TenantId, Guid ReservationId, AuditContext Audit);

/// <summary>Giriş gününden bugüne kadar eksik gece ücretlerini yazar; ikinci çalıştırma etkisizdir (Spec 042 KK2).</summary>
public sealed class PostNightsHandler(IReservationRepository reservations, FolioAccess access, IClock clock, IHotelUnitOfWork unitOfWork, PackageNightSupplier? packages = null)
    : ICommandHandler<PostNightsCommand, int>
{
    public async Task<Result<int>> Handle(PostNightsCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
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
        var posted = NightPoster.Post(folio, reservation, clock.LocalToday(), command.Audit, clock.UtcNow, await PackageNightSupplier.For(packages, command.TenantId, reservation.Id, ct));
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        if (posted.Value > 0 || folio.PendingChanges.Count > 0)
        {
            await unitOfWork.Commit(ct);
        }

        return posted.Value;
    }
}

/// <summary>PaymentId istemci idempotency anahtarıdır. Method: Cash, Card, BankTransfer, Comp. Currency boşsa folio para birimi.</summary>
public sealed record TakePaymentCommand(
    TenantId TenantId, Guid ReservationId, Guid PaymentId, string Method, decimal Amount, string? Currency, bool IsDeposit, AuditContext Audit, Guid? FolioId = null);

public sealed record PaymentResult(Guid PaymentId, string FolioCurrency, decimal FolioAmount, string Currency, decimal Amount, decimal? Rate, decimal Balance);

public sealed class TakePaymentHandler(
    IReservationRepository reservations, FolioAccess access, CurrencyConverter converter, CompPaymentAuthorizer comps, IClock clock, IHotelUnitOfWork unitOfWork)
    : ICommandHandler<TakePaymentCommand, PaymentResult>
{
    public async Task<Result<PaymentResult>> Handle(TakePaymentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (!Enum.TryParse<FolioEntryKind>(command.Method, true, out var method) || !FolioKinds.IsPayment(method))
        {
            return HotelErrors.InvalidEntryKind;
        }

        var currency = string.IsNullOrWhiteSpace(command.Currency) ? reservation.Currency : command.Currency.Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return HotelErrors.UnsupportedCurrency;
        }

        var resolved = await access.Resolve(command.TenantId, reservation, command.FolioId, command.Audit, ct);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var folio = resolved.Value;
        if (folio.FindEntry(command.PaymentId) is { } existing)
        {
            var original = existing.Original ?? existing.Amount;
            return !existing.IsReversal && existing.Kind == method && original.Currency == currency && original.Amount == command.Amount && existing.IsDeposit == command.IsDeposit
                ? Result.Success(Of(existing, folio))
                : HotelErrors.DuplicateRequestMismatch;
        }

        var allowed = command.IsDeposit
            ? reservation.Status is ReservationStatus.Approved or ReservationStatus.CheckedIn
            : reservation.Status == ReservationStatus.CheckedIn;
        if (!allowed)
        {
            return HotelErrors.StayNotInHouse;
        }

        if (!HotelRules.IsAmount(command.Amount))
        {
            return HotelErrors.InvalidPayment;
        }

        var converted = await converter.ToFolio(command.TenantId, Money.Of(command.Amount, currency), folio.Currency, ct);
        if (converted.IsFailure)
        {
            return converted.Error;
        }

        Guid? player = null;
        if (method == FolioEntryKind.Comp)
        {
            var authorized = await comps.Authorize(command.TenantId, reservation, converted.Value.Folio, ct);
            if (authorized.IsFailure)
            {
                return authorized.Error;
            }

            player = authorized.Value;
        }

        var entry = folio.TakePayment(
            command.PaymentId, method, converted.Value.Folio, command.IsDeposit, converted.Value.Original, converted.Value.Rate, player, command.Audit, clock.UtcNow);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        await unitOfWork.Commit(ct);
        return Of(entry.Value, folio);
    }

    private static PaymentResult Of(FolioEntry e, Folio folio)
    {
        var original = e.Original ?? e.Amount;
        return new PaymentResult(e.Id, folio.Currency, e.Amount.Amount, original.Currency, original.Amount, e.Rate, folio.Balance);
    }
}

/// <summary>RequestId istemci idempotency anahtarıdır. Note'a kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RequestReversalCommand(TenantId TenantId, Guid FolioId, Guid RequestId, Guid EntryId, string Note, AuditContext Audit);

public sealed class RequestReversalHandler(IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<RequestReversalCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestReversalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var folio = await folios.Get(command.TenantId, command.FolioId, ct);
        if (folio is null)
        {
            return HotelErrors.FolioNotFound;
        }

        if (folio.FindReversal(command.RequestId) is { } existing)
        {
            return existing.EntryId == command.EntryId ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var result = folio.RequestReversal(command.RequestId, command.EntryId, command.Note, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.Commit(ct);
        return command.RequestId;
    }
}

public sealed record DecideReversalCommand(TenantId TenantId, Guid FolioId, Guid RequestId, bool Approve, AuditContext Audit);

/// <summary>İsteği başka bir kullanıcı onaylar/reddeder (Spec 042 KK5); onayda folio hâlâ açık olmalıdır.</summary>
public sealed class DecideReversalHandler(IFolioRepository folios, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<DecideReversalCommand>
{
    public async Task<Result> Handle(DecideReversalCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var folio = await folios.Get(command.TenantId, command.FolioId, ct);
        if (folio is null)
        {
            return HotelErrors.FolioNotFound;
        }

        var result = folio.DecideReversal(command.RequestId, command.Approve, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record CheckOutCommand(TenantId TenantId, Guid ReservationId, AuditContext Audit);

/// <summary>Çıkış (Spec 042 KK7): eksik geceler yazılır, bakiye sıfır olmalı; folio ve konaklama kapanır, oda Dirty olur. Tekrar istek etkisizdir.</summary>
public sealed class CheckOutHandler(
    IReservationRepository reservations, IRoomRepository rooms, FolioAccess access, IClock clock, IHotelUnitOfWork unitOfWork, StayKeyCanceller? keys = null,
    PackageNightSupplier? packages = null)
    : ICommandHandler<CheckOutCommand>
{
    public async Task<Result> Handle(CheckOutCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var reservation = await reservations.Get(command.TenantId, command.ReservationId, ct);
        if (reservation is null)
        {
            return HotelErrors.ReservationNotFound;
        }

        if (reservation.Status == ReservationStatus.CheckedOut)
        {
            return Result.Success();
        }

        if (reservation.Status != ReservationStatus.CheckedIn || reservation.RoomId is not { } roomId)
        {
            return HotelErrors.InvalidStatus;
        }

        var folio = await access.GetOrOpen(command.TenantId, reservation, command.Audit, ct);
        var now = clock.UtcNow;
        var posted = NightPoster.Post(folio, reservation, clock.LocalToday(), command.Audit, now, await PackageNightSupplier.For(packages, command.TenantId, reservation.Id, ct));
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        var closed = folio.Close(command.Audit, now);
        if (closed.IsFailure)
        {
            return closed;
        }

        foreach (var split in await access.Splits(command.TenantId, reservation.Id, ct))
        {
            var splitClosed = split.Close(command.Audit, now);
            if (splitClosed.IsFailure && splitClosed.Error != HotelErrors.FolioClosed)
            {
                return splitClosed;
            }
        }

        var departed = reservation.CheckOut(command.Audit, now);
        if (departed.IsFailure)
        {
            return departed;
        }

        (await rooms.Get(command.TenantId, roomId, ct))?.MarkDirty(command.Audit, now);
        if (keys is not null)
        {
            await keys.CancelAll(command.TenantId, reservation.Id, command.Audit, now, ct);
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetFolioQuery(TenantId TenantId, Guid FolioId);

public sealed record FolioEntryView(
    Guid Id, string Kind, string Direction, decimal Amount, decimal TaxRatePercent, decimal Tax, string Description, DateOnly? NightDate, Guid? ReversesEntryId,
    bool IsDeposit, string? OriginalCurrency, decimal? OriginalAmount, decimal? Rate, Guid? PlayerId, DateTimeOffset At, Guid? TransferredFromEntryId = null);

public sealed record FolioReversalView(Guid Id, Guid EntryId, string Note, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record FolioView(
    Guid Id, string Currency, string Status, decimal Debit, decimal Credit, decimal Balance, decimal TaxTotal, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt,
    IReadOnlyList<FolioEntryView> Entries, IReadOnlyList<FolioReversalView> Reversals, Guid? ReservationId = null, int Window = 1, string? Label = null);

public sealed class GetFolioHandler(IFolioRepository folios) : IQueryHandler<GetFolioQuery, FolioView?>
{
    public async Task<FolioView?> Handle(GetFolioQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var f = await folios.Get(query.TenantId, query.FolioId, ct);
        return f is null
            ? null
            : new FolioView(
                f.Id, f.Currency, f.Status.ToString(), f.DebitTotal, f.CreditTotal, f.Balance, f.TaxTotal, f.OpenedAt, f.ClosedAt,
                f.Entries.OrderBy(e => e.At).Select(e => new FolioEntryView(
                    e.Id, e.Kind.ToString(), e.Direction.ToString(), e.Amount.Amount, e.TaxRatePercent, e.Tax, e.Description, e.NightDate, e.ReversesEntryId, e.IsDeposit,
                    e.Original?.Currency, e.Original?.Amount, e.Rate, e.PlayerId, e.At, e.TransferredFromEntryId)).ToList(),
                f.Reversals.OrderBy(r => r.RequestedAt).Select(r => new FolioReversalView(
                    r.Id, r.EntryId, r.Note, r.Decision.Status.ToString(), r.Decision.RequestedBy.Value, r.Decision.DecidedBy?.Value)).ToList(),
                f.ReservationId, f.Window, f.Label);
    }
}

/// <summary>
/// Comp ödemesinin her seferinde yeniden denetimi: oyuncu casino talebinden gelmeli; rezervasyondaki misafir o oyuncuya bağlı olmalı
/// (bağ belge eşleşmesiyle kurulmuştur); sonra oda comp hakkı (kilit altında).
/// </summary>
public sealed class CompPaymentAuthorizer(IRoomCompGuard comps, IGuestRepository guests)
{
    public async Task<Result<Guid>> Authorize(TenantId tenantId, Reservation reservation, Money amount, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        if (reservation.PlayerId is not { } playerId)
        {
            return HotelErrors.CompPlayerRequired;
        }

        if (!reservation.PlayerFromCasinoRequest)
        {
            return HotelErrors.CompNotFromCasinoRequest;
        }

        var guest = reservation.GuestId is { } guestId ? await guests.Get(tenantId, guestId, ct) : null;
        if (guest is null || guest.PlayerId != playerId)
        {
            return HotelErrors.CompGuestMismatch;
        }

        var ok = await comps.Check(tenantId, playerId, amount, ct);
        return ok.IsFailure ? ok.Error : playerId;
    }
}
