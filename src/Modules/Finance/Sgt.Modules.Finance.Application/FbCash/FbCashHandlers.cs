using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.FbCash;

/// <summary>Bekleyen F&B nakit tahsilatını kasiyerin kendi açık vardiyasına uygular. Ödeme kimliği idempotency anahtarıdır.</summary>
public sealed record ApplyFbCashCommand(TenantId TenantId, Guid PaymentId, Guid ShiftId, AuditContext Audit);

/// <summary>
/// Pending kaydı, komutu veren kasiyerin açık vardiyasındaki çekmeceye nakit girişi olarak yazar (vardiya sahibi şartı). Tekrar istek
/// (kayıt zaten bu vardiyada Applied) sonucu değiştirmez; başka vardiyada uygulanmışsa çakışmadır.
/// </summary>
public sealed class ApplyFbCashHandler(IFbCashReceiptRepository receipts, IShiftRepository shifts, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ApplyFbCashCommand>
{
    public async Task<Result> Handle(ApplyFbCashCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        await receipts.LockForApply(command.TenantId, command.PaymentId, ct);
        var receipt = await receipts.Get(command.TenantId, command.PaymentId, ct);
        if (receipt is null)
        {
            return FinanceErrors.FbCashNotFound;
        }

        if (receipt.Status == FbCashReceiptStatus.Applied && receipt.ShiftId == command.ShiftId)
        {
            return Result.Success();
        }

        if (receipt.Status != FbCashReceiptStatus.Pending)
        {
            return FinanceErrors.FbCashNotPending;
        }

        var shift = await shifts.Get(command.TenantId, command.ShiftId, ct);
        if (shift is null)
        {
            return FinanceErrors.ShiftNotFound;
        }

        var now = clock.UtcNow;
        var received = shift.ReceiveFbCash(command.PaymentId, receipt.Amount, command.Audit, now);
        if (received.IsFailure)
        {
            return received.Error;
        }

        await receipts.MarkApplied(receipt, shift.Id, command.Audit, now, ct);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>İmleç: (ReceivedAt, PaymentId) çiftinden önceki kayıtlar; "ticks.guid".</summary>
public sealed record ListFbCashReceiptsQuery(TenantId TenantId, FbCashReceiptStatus? Status, string? Cursor, int Limit);

public sealed record FbCashReceiptPage(IReadOnlyList<FbCashReceiptView> Items, string? NextCursor);

public sealed class ListFbCashReceiptsHandler(IFbCashReceiptQuery query) : IQueryHandler<ListFbCashReceiptsQuery, FbCashReceiptPage>
{
    public const int MaxLimit = 100;

    public async Task<FbCashReceiptPage> Handle(ListFbCashReceiptsQuery request, CancellationToken ct)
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

        var rows = await query.List(request.TenantId, new FbCashReceiptFilter(request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? $"{items[^1].ReceivedAt.UtcTicks}.{items[^1].PaymentId}" : null;
        return new FbCashReceiptPage(items, next);
    }
}
