using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.FoodBeverage.Application.Ports;
using Sgt.Modules.FoodBeverage.Application.Stock;
using Sgt.Modules.FoodBeverage.Domain;
using Sgt.Modules.Loyalty.Contracts;

namespace Sgt.Modules.FoodBeverage.Application.Tabs;

/// <summary>TabId istemci idempotency anahtarıdır. Place: masa veya makine etiketi.</summary>
public sealed record OpenTabCommand(TenantId TenantId, Guid TabId, Guid OutletId, string Place, string Currency, Guid? PlayerId, AuditContext Audit);

/// <summary>Adisyon açar (Spec 031 KK3).</summary>
public sealed class OpenTabHandler(ITabRepository tabs, IOutletRepository outlets, IPlayerStatusQuery players, IClock clock, IFbUnitOfWork unitOfWork)
    : ICommandHandler<OpenTabCommand, Guid>
{
    public async Task<Result<Guid>> Handle(OpenTabCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await tabs.Get(command.TenantId, command.TabId, ct) is { } existing)
        {
            return existing.OutletId == command.OutletId && existing.Place == (command.Place ?? string.Empty).Trim()
                && string.Equals(existing.Currency, (command.Currency ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) && existing.PlayerId == command.PlayerId
                ? existing.Id
                : FbErrors.DuplicateRequestMismatch;
        }

        if (await outlets.Get(command.TenantId, command.OutletId, ct) is null)
        {
            return FbErrors.OutletNotFound;
        }

        if (command.PlayerId is { } player && await players.GetStatus(command.TenantId, player, ct) is null)
        {
            return FbErrors.PlayerNotFound;
        }

        var tab = Tab.Open(command.TabId, command.TenantId, command.OutletId, command.Place, command.Currency, command.PlayerId, command.Audit, clock.UtcNow);
        if (tab.IsFailure)
        {
            return tab.Error;
        }

        tabs.Add(tab.Value);
        await unitOfWork.Commit(ct);
        return tab.Value.Id;
    }
}

/// <summary>LineId istemci idempotency anahtarıdır.</summary>
public sealed record AddTabLineCommand(TenantId TenantId, Guid TabId, Guid LineId, Guid MenuItemId, int Quantity, AuditContext Audit);

public sealed class AddTabLineHandler(ITabRepository tabs, IMenuRepository menu, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<AddTabLineCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddTabLineCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tab = await tabs.Get(command.TenantId, command.TabId, ct);
        if (tab is null)
        {
            return FbErrors.TabNotFound;
        }

        if (tab.FindLine(command.LineId) is { } existing)
        {
            return existing.MenuItemId == command.MenuItemId && existing.Quantity == command.Quantity ? existing.Id : FbErrors.DuplicateRequestMismatch;
        }

        var item = await menu.Get(command.TenantId, command.MenuItemId, ct);
        if (item is null)
        {
            return FbErrors.ItemNotFound;
        }

        var line = tab.AddLine(command.LineId, item, command.Quantity, command.Audit, clock.UtcNow);
        if (line.IsFailure)
        {
            return line.Error;
        }

        await unitOfWork.Commit(ct);
        return line.Value.Id;
    }
}

/// <summary>RequestId istemci idempotency anahtarıdır. Note'a kişisel/sağlık verisi yazılmaz.</summary>
public sealed record RequestLineVoidCommand(TenantId TenantId, Guid TabId, Guid RequestId, Guid LineId, string Note, AuditContext Audit);

public sealed class RequestLineVoidHandler(ITabRepository tabs, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<RequestLineVoidCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RequestLineVoidCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tab = await tabs.Get(command.TenantId, command.TabId, ct);
        if (tab is null)
        {
            return FbErrors.TabNotFound;
        }

        if (tab.FindVoid(command.RequestId) is { } existing)
        {
            return existing.LineId == command.LineId ? existing.Id : FbErrors.DuplicateRequestMismatch;
        }

        var result = tab.RequestVoid(command.RequestId, command.LineId, command.Note, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.Commit(ct);
        return command.RequestId;
    }
}

public sealed record DecideLineVoidCommand(TenantId TenantId, Guid TabId, Guid RequestId, bool Approve, AuditContext Audit);

/// <summary>İptal isteğini başka bir kullanıcı onaylar/reddeder (Spec 031 KK5).</summary>
public sealed class DecideLineVoidHandler(ITabRepository tabs, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<DecideLineVoidCommand>
{
    public async Task<Result> Handle(DecideLineVoidCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tab = await tabs.Get(command.TenantId, command.TabId, ct);
        if (tab is null)
        {
            return FbErrors.TabNotFound;
        }

        var result = tab.DecideVoid(command.RequestId, command.Approve, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record AssignTabPlaceCommand(TenantId TenantId, Guid TabId, string Place, AuditContext Audit);

public sealed class AssignTabPlaceHandler(ITabRepository tabs, IClock clock, IFbUnitOfWork unitOfWork) : ICommandHandler<AssignTabPlaceCommand>
{
    public async Task<Result> Handle(AssignTabPlaceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tab = await tabs.Get(command.TenantId, command.TabId, ct);
        if (tab is null)
        {
            return FbErrors.TabNotFound;
        }

        var result = tab.AssignPlace(command.Place, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>PaymentId istemci idempotency anahtarıdır. Method: Cash, Comp (PlayerId), RoomCharge (RoomReference).</summary>
public sealed record PaymentLine(Guid PaymentId, string Method, decimal Amount, Guid? PlayerId, string? RoomReference);

public sealed record CloseTabCommand(TenantId TenantId, Guid TabId, IReadOnlyList<PaymentLine> Payments, AuditContext Audit);

/// <summary>Comp ödemesi kuralları (Spec 033 KK1–KK2): oyuncu var ve kısıtlı değil, kalan Food comp hakkı yeterli; oyuncu başına kilit.</summary>
public sealed class CompPaymentGuard(IPlayerStatusQuery players, IPlayerCompQuery comps, ITabRepository tabs)
{
    public async Task<Result> Check(TenantId tenantId, Tab tab, IReadOnlyList<PaymentInput> payments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(payments);
        var wanted = payments.Where(p => p is { Method: PaymentMethod.Comp, PlayerId: not null, Amount: > 0 })
            .GroupBy(p => p.PlayerId!.Value)
            .OrderBy(g => g.Key);

        foreach (var group in wanted)
        {
            // Aynı oyuncunun paralel kapatmaları serileştirilir; hak okuma ile yazma aynı kilit altında olur.
            await tabs.LockPlayerComp(tenantId, group.Key, ct);
            var status = await players.GetStatus(tenantId, group.Key, ct);
            if (status is null)
            {
                return FbErrors.PlayerNotFound;
            }

            if (status.IsRestricted)
            {
                return FbErrors.PlayerRestricted;
            }

            var granted = (await comps.EffectiveFoodComp(tenantId, group.Key, ct)).Where(c => c.Currency == tab.Currency).Sum(c => c.Amount);
            var redeemed = (await tabs.RedeemedComp(tenantId, group.Key, tab.Id, ct)).Where(c => c.Currency == tab.Currency).Sum(c => c.Amount);
            if (group.Sum(p => p.Amount) > granted - redeemed)
            {
                return FbErrors.CompInsufficient;
            }
        }

        return Result.Success();
    }
}

/// <summary>Hesabı kapatır (Spec 031 KK7, 032 KK3, 033). Tekrar istek aynı ödemelerle etkisizdir.</summary>
public sealed class CloseTabHandler(ITabRepository tabs, CompPaymentGuard guard, StockConsumer consumer, IClock clock, IFbUnitOfWork unitOfWork)
    : ICommandHandler<CloseTabCommand>
{
    public async Task<Result> Handle(CloseTabCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tab = await tabs.Get(command.TenantId, command.TabId, ct);
        if (tab is null)
        {
            return FbErrors.TabNotFound;
        }

        var inputs = new List<PaymentInput>();
        foreach (var p in command.Payments ?? [])
        {
            if (!Enum.TryParse<PaymentMethod>(p.Method, true, out var method) || !Enum.IsDefined(method))
            {
                return FbErrors.InvalidPayment;
            }

            inputs.Add(new PaymentInput(p.PaymentId, method, p.Amount, p.PlayerId, p.RoomReference));
        }

        if (!tab.IsOpen)
        {
            return tab.HasSamePayments(inputs) ? Result.Success() : FbErrors.TabAlreadyClosed;
        }

        var allowed = await guard.Check(command.TenantId, tab, inputs, ct);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        var closed = tab.Close(inputs, command.Audit, clock.UtcNow);
        if (closed.IsFailure)
        {
            return closed;
        }

        var consumed = await consumer.Consume(tab, command.Audit, ct);
        if (consumed.IsFailure)
        {
            return consumed;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record GetTabQuery(TenantId TenantId, Guid TabId);

public sealed record TabLineView(Guid Id, Guid MenuItemId, string Name, int Quantity, decimal UnitPrice, decimal TaxRatePercent, decimal Total, decimal TaxAmount, Guid? ReversesLineId);

public sealed record VoidRequestView(Guid Id, Guid LineId, string Note, string Status, Guid RequestedBy, Guid? DecidedBy);

public sealed record TabPaymentView(Guid Id, string Method, decimal Amount, Guid? PlayerId, string? RoomReference);

public sealed record TabView(
    Guid Id, Guid OutletId, string Place, string Currency, Guid? PlayerId, string Status, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt,
    decimal Total, decimal TaxTotal, IReadOnlyList<TabLineView> Lines, IReadOnlyList<VoidRequestView> VoidRequests, IReadOnlyList<TabPaymentView> Payments);

public sealed class GetTabHandler(ITabRepository tabs) : IQueryHandler<GetTabQuery, TabView?>
{
    public async Task<TabView?> Handle(GetTabQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var t = await tabs.Get(query.TenantId, query.TabId, ct);
        return t is null
            ? null
            : new TabView(
                t.Id, t.OutletId, t.Place, t.Currency, t.PlayerId, t.Status.ToString(), t.OpenedAt, t.ClosedAt, t.Total, t.TaxTotal,
                t.Lines.Select(l => new TabLineView(l.Id, l.MenuItemId, l.Name, l.Quantity, l.UnitPrice.Amount, l.TaxRatePercent, l.Total, l.TaxAmount, l.ReversesLineId)).ToList(),
                t.VoidRequests.Select(v => new VoidRequestView(v.Id, v.LineId, v.Note, v.Decision.Status.ToString(), v.Decision.RequestedBy.Value, v.Decision.DecidedBy?.Value)).ToList(),
                t.Payments.Select(p => new TabPaymentView(p.Id, p.Method.ToString(), p.Amount.Amount, p.PlayerId, p.RoomReference)).ToList());
    }
}

public sealed record ListTabsQuery(TenantId TenantId, Guid? OutletId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record TabSummary(Guid Id, Guid OutletId, string Place, string Currency, string Status, DateTimeOffset OpenedAt, decimal Total);

/// <summary>NextBeforeAt/NextBeforeId: sonraki sayfa için imleç; son sayfada null.</summary>
public sealed record TabPage(IReadOnlyList<TabSummary> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListTabsHandler(ITabRepository tabs) : IQueryHandler<ListTabsQuery, TabPage>
{
    private const int MaxTake = 100;

    public async Task<TabPage> Handle(ListTabsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        TabStatus? status = Enum.TryParse<TabStatus>(query.Status, true, out var s) ? s : null;
        var rows = await tabs.List(query.TenantId, new TabPageRequest(query.OutletId, status, query.BeforeAt, query.BeforeId, take), ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new TabPage(
            page.Select(t => new TabSummary(t.Id, t.OutletId, t.Place, t.Currency, t.Status.ToString(), t.OpenedAt, t.Total)).ToList(),
            more ? page[^1].OpenedAt : null,
            more ? page[^1].Id : null);
    }
}
