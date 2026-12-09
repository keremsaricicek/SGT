using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PromoCash;

/// <summary>Bekleyen turnuva nakit hareketini kasiyerin kendi açık vardiyasına uygular. Hareket kimliği idempotency anahtarıdır.</summary>
public sealed record ApplyPromoCashCommand(TenantId TenantId, Guid MovementId, Guid ShiftId, AuditContext Audit);

/// <summary>
/// Pending kaydı komutu veren kasiyerin açık vardiyasındaki çekmeceye yazar. Nakit çıkışlarında (iade, ödül) uygulayan, olayı başlatandan FARKLI olmalıdır (dört göz);
/// iade için asıl giriş ücreti çekmeceye alınmış olmalıdır. Tekrar istek (bu vardiyada zaten Applied) sonucu değiştirmez.
/// </summary>
public sealed class ApplyPromoCashHandler(IPromoCashRepository movements, IShiftRepository shifts, IFinanceUnitOfWork unitOfWork, IClock clock) : ICommandHandler<ApplyPromoCashCommand>
{
    public async Task<Result> Handle(ApplyPromoCashCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        await movements.LockForApply(command.TenantId, command.MovementId, ct);
        var movement = await movements.Get(command.TenantId, command.MovementId, ct);
        if (movement is null)
        {
            return FinanceErrors.PromoCashNotFound;
        }

        if (movement.Status == PromoCashStatus.Applied && movement.ShiftId == command.ShiftId)
        {
            return Result.Success();
        }

        if (movement.Status != PromoCashStatus.Pending)
        {
            return FinanceErrors.PromoCashNotPending;
        }

        if (movement.IsOutflow && movement.Audit.Actor == command.Audit.Actor)
        {
            return FinanceErrors.PromoCashSameActor;
        }

        if (movement.Kind == PromoCashKind.EntryFeeRefund)
        {
            var fee = await movements.Get(command.TenantId, PromoCashIds.For(command.TenantId, PromoCashKind.EntryFee, movement.SourceId), ct);
            if (fee is not { Status: PromoCashStatus.Applied } || fee.Amount.Currency != movement.Amount.Currency || fee.Amount.Amount < movement.Amount.Amount)
            {
                return FinanceErrors.PromoCashFeeNotApplied;
            }
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        if (shift.CashierId != command.Audit.Actor)
        {
            return FinanceErrors.NotShiftOwner;
        }

        if (!shift.IsOpen)
        {
            return FinanceErrors.ShiftClosed;
        }

        var now = clock.UtcNow;
        var done = PromoCashPosting.Post(shift, movement, command.Audit, now);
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
public sealed record ListPromoCashQuery(TenantId TenantId, PromoCashStatus? Status, PromoCashKind? Kind, string? Cursor, int Limit);

public sealed record PromoCashPage(IReadOnlyList<PromoCashView> Items, string? NextCursor);

public sealed class ListPromoCashHandler(IPromoCashQuery query) : IQueryHandler<ListPromoCashQuery, PromoCashPage>
{
    public const int MaxLimit = 100;

    public async Task<PromoCashPage> Handle(ListPromoCashQuery request, CancellationToken ct)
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

        var rows = await query.List(request.TenantId, new PromoCashFilter(request.Status, request.Kind, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new PromoCashPage(items, rows.Count > limit ? $"{items[^1].ReceivedAt.UtcTicks}.{items[^1].Id}" : null);
    }
}
