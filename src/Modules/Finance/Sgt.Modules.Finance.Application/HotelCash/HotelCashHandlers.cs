using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.HotelCash;

/// <summary>Bekleyen otel nakit hareketini kasiyerin kendi açık vardiyasına uygular. Hareket kimliği idempotency anahtarıdır.</summary>
public sealed record ApplyHotelCashCommand(TenantId TenantId, Guid MovementId, Guid ShiftId, AuditContext Audit);

/// <summary>
/// Pending kaydı, komutu veren kasiyerin açık vardiyasındaki çekmeceye nakit girişi (Receipt) ya da çıkışı (Refund; çekmece yetmelidir) olarak yazar.
/// Tekrar istek (kayıt zaten bu vardiyada Applied) sonucu değiştirmez; başka vardiyada uygulanmışsa çakışmadır.
/// </summary>
public sealed class ApplyHotelCashHandler(IHotelCashRepository movements, IShiftRepository shifts, IFinanceUnitOfWork unitOfWork, IClock clock) : ICommandHandler<ApplyHotelCashCommand>
{
    public async Task<Result> Handle(ApplyHotelCashCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        await movements.LockForApply(command.TenantId, command.MovementId, ct);
        var movement = await movements.Get(command.TenantId, command.MovementId, ct);
        if (movement is null)
        {
            return FinanceErrors.HotelCashNotFound;
        }

        if (movement.Status == HotelCashStatus.Applied && movement.ShiftId == command.ShiftId)
        {
            return Result.Success();
        }

        if (movement.Status != HotelCashStatus.Pending)
        {
            return FinanceErrors.HotelCashNotPending;
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var now = clock.UtcNow;
        var done = movement.Kind == HotelCashKind.Receipt
            ? shift.ReceiveHotelCash(movement.Id, movement.Amount, command.Audit, now)
            : shift.RefundHotelCash(movement.Id, movement.Amount, command.Audit, now);
        if (done.IsFailure)
        {
            return done.Error;
        }

        await movements.MarkApplied(movement, shift.Id, command.Audit, now, ct);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>İmleç: (ReceivedAt, Id) çiftinden önceki kayıtlar; "ticks.guid".</summary>
public sealed record ListHotelCashQuery(TenantId TenantId, HotelCashStatus? Status, string? Cursor, int Limit);

public sealed record HotelCashPage(IReadOnlyList<HotelCashView> Items, string? NextCursor);

public sealed class ListHotelCashHandler(IHotelCashQuery query) : IQueryHandler<ListHotelCashQuery, HotelCashPage>
{
    public const int MaxLimit = 100;

    public async Task<HotelCashPage> Handle(ListHotelCashQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var limit = Math.Clamp(request.Limit <= 0 ? 50 : request.Limit, 1, MaxLimit);
        var parts = request.Cursor?.Split('.', 2);
        DateTimeOffset? before = null;
        Guid? beforeId = null;
        if (parts is { Length: 2 } && long.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id))
        {
            before = new DateTimeOffset(ticks, TimeSpan.Zero);
            beforeId = id;
        }

        var rows = await query.List(request.TenantId, new HotelCashFilter(request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new HotelCashPage(items, rows.Count > limit ? $"{items[^1].ReceivedAt.UtcTicks}.{items[^1].Id}" : null);
    }
}
