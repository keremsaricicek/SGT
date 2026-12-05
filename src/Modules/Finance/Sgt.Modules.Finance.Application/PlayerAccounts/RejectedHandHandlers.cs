using Sgt.BuildingBlocks;
using Sgt.Modules.Finance.Application.Ports;
using Sgt.Modules.Finance.Domain;

namespace Sgt.Modules.Finance.Application.PlayerAccounts;

/// <summary>İmleç: (RejectedAt, RequestId) çiftinden önceki kayıtlar; "ticks.guid".</summary>
public sealed record ListRejectedHandsQuery(TenantId TenantId, RejectedHandStatus? Status, string? Cursor, int Limit);

public sealed record RejectedHandPage(IReadOnlyList<RejectedHandView> Items, string? NextCursor);

public sealed class ListRejectedHandsHandler(IRejectedHandQuery query) : IQueryHandler<ListRejectedHandsQuery, RejectedHandPage>
{
    public const int MaxLimit = 100;

    public async Task<RejectedHandPage> Handle(ListRejectedHandsQuery request, CancellationToken ct)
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

        var rows = await query.List(request.TenantId, new RejectedHandFilter(request.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new RejectedHandPage(items, rows.Count > limit ? $"{items[^1].RejectedAt.UtcTicks}.{items[^1].RequestId}" : null);
    }
}

/// <summary>Reddedilen el sonucunu yeniden uygular. Audit: yeniden uygulamayı yapan kullanıcı.</summary>
public sealed record ReapplyHandResultCommand(TenantId TenantId, Guid RequestId, AuditContext Audit);

/// <summary>
/// Geçici nedenle (Retryable) reddedilmiş el sonucunu, neden giderildikten sonra aynı RequestId ile yeniden uygular (Spec 019, Finans denetimi F1).
/// El, ilk girişteki denetim bilgisiyle (inspector) işlenir; yeniden uygulayan kullanıcı kayıt ve olayda yer alır. İdempotent: işlem anahtarı RequestId'dir;
/// zaten uygulanmışsa başarı döner. Hâlâ geçici bir neden varsa kayıt Retryable kalır ve hata döner; kalıcı nedende Rejected'a geçer.
/// </summary>
public sealed class ReapplyHandResultHandler(
    RecordHandHandler hands, RequestChipAdjustmentHandler adjustments, IRejectedHandRepository rejected, IFinanceUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<ReapplyHandResultCommand>
{
    public async Task<Result> Handle(ReapplyHandResultCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = await rejected.Get(command.TenantId, command.RequestId, ct);
        if (item is null)
        {
            return FinanceErrors.HandResultNotFound;
        }

        if (item.Status == RejectedHandStatus.Applied)
        {
            return Result.Success();
        }

        if (item.Status == RejectedHandStatus.Rejected)
        {
            return FinanceErrors.HandResultNotRetryable;
        }

        Result result = item.Kind == RejectedHandResult.AdjustmentKind
            ? await adjustments.Handle(new RequestChipAdjustmentCommand(item.TenantId, item.RequestId, item.PlayerId, item.TableCode, item.Currency, item.ChipDelta, item.Audit), ct)
            : await hands.Handle(new RecordHandCommand(item.TenantId, item.RequestId, item.PlayerId, item.TableCode, item.Currency, item.ChipDelta, item.Audit, item.Bet), ct);
        if (result.IsSuccess)
        {
            await rejected.Resolve(item, RejectedHandStatus.Applied, null, command.Audit, clock.UtcNow, ct);
            await unitOfWork.Commit(ct);
            return Result.Success();
        }

        if (RejectedHandResult.IsTemporary(result.Error.Code))
        {
            return result.Error; // neden sürüyor: kayıt Retryable kalır
        }

        await rejected.Resolve(item, RejectedHandStatus.Rejected, result.Error.Code, command.Audit, clock.UtcNow, ct);
        await unitOfWork.Commit(ct);
        return result.Error;
    }
}
