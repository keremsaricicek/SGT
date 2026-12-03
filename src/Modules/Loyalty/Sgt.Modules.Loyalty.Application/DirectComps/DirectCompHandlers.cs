using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.DirectComps;

/// <summary>CompId istemcinin idempotency anahtarıdır. Kind: Food, Room, Transport, Cashback, Cash.</summary>
public sealed record GiveDirectCompCommand(
    TenantId TenantId, Guid CompId, Guid PlayerId, string Kind, string Currency, decimal Amount, string Description, AuditContext Audit);

/// <summary>Doğrudan comp verir (Spec 022 KK1–KK6). Eşik üstü Pending kalır.</summary>
public sealed class GiveDirectCompHandler(
    IDirectCompRepository comps, IPlayerStatusQuery players, CompContextReader context, CompRateProvider rates, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<GiveDirectCompCommand, Guid>
{
    public async Task<Result<Guid>> Handle(GiveDirectCompCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.TryParse<CompKind>(command.Kind, true, out var kind) || !Enum.IsDefined(kind))
        {
            return LoyaltyErrors.InvalidCompKind;
        }

        var currency = (command.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (!SupportedCurrencies.IsSupported(currency))
        {
            return LoyaltyErrors.UnsupportedCurrency;
        }

        if (await comps.Get(command.TenantId, command.CompId, ct) is { } existing)
        {
            return existing.PlayerId == command.PlayerId && existing.Kind == kind && existing.Amount.Currency == currency && existing.Amount.Amount == command.Amount
                ? existing.Id
                : LoyaltyErrors.DuplicateRequestMismatch;
        }

        var player = await players.GetStatus(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return LoyaltyErrors.PlayerNotFound;
        }

        if (player.IsRestricted)
        {
            return LoyaltyErrors.PlayerRestricted;
        }

        var rate = await rates.Rate(command.TenantId, currency, ct);
        if (rate is null)
        {
            return LoyaltyErrors.RateMissing;
        }

        var ctx = await context.For(command.TenantId, command.Audit.Actor, ct);
        var comp = DirectComp.Create(
            command.CompId, command.TenantId, command.PlayerId, kind, Money.Of(command.Amount, currency), rate.Value, command.Description,
            ctx.Policy, ctx.GivenTodayTry, command.Audit, ctx.Now);
        if (comp.IsFailure)
        {
            return comp.Error;
        }

        comps.Add(comp.Value);
        await unitOfWork.Commit(ct);
        return comp.Value.Id;
    }
}

public sealed record DecideDirectCompCommand(TenantId TenantId, Guid CompId, bool Approve, AuditContext Audit);

/// <summary>Pending comp onayı/reddi (Spec 022 KK3–KK4). Onayda kısıt, kur, tavan ve günlük toplam yeniden okunur.</summary>
public sealed class DecideDirectCompHandler(
    IDirectCompRepository comps, IPlayerStatusQuery players, CompContextReader context, CompRateProvider rates, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<DecideDirectCompCommand>
{
    public async Task<Result> Handle(DecideDirectCompCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var comp = await comps.Get(command.TenantId, command.CompId, ct);
        if (comp is null)
        {
            return LoyaltyErrors.CompNotFound;
        }

        var rate = 0m;
        if (command.Approve)
        {
            // Onay ile verme arasında oyuncu kısıtlanmış olabilir; yoksa da onaylanmaz.
            if ((await players.GetStatus(command.TenantId, comp.PlayerId, ct))?.IsRestricted != false)
            {
                return LoyaltyErrors.PlayerRestricted;
            }

            rate = await rates.Rate(command.TenantId, comp.Amount.Currency, ct) ?? 0m;
        }

        var ctx = await context.ForRequestDay(command.TenantId, comp.RequestedBy, comp.RequestedAt, comp.Id, ct);
        var result = comp.Decide(command.Approve, rate, ctx.Policy, ctx.GivenTodayTry, command.Audit, ctx.Now);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListDirectCompsQuery(TenantId TenantId, Guid? PlayerId, string? Status, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record DirectCompView(
    Guid Id, Guid PlayerId, string Kind, string Currency, decimal Amount, decimal TryRate, decimal TryAmount, string Description,
    string Status, DateTimeOffset RequestedAt, Guid RequestedBy, Guid? DecidedBy, DateTimeOffset? DecidedAt);

/// <summary>NextBeforeAt/NextBeforeId: sonraki sayfa için imleç; son sayfada null.</summary>
public sealed record DirectCompPage(IReadOnlyList<DirectCompView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListDirectCompsHandler(IDirectCompReader reader) : IQueryHandler<ListDirectCompsQuery, DirectCompPage>
{
    private const int MaxTake = 100;

    public async Task<DirectCompPage> Handle(ListDirectCompsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        DirectCompStatus? status = Enum.TryParse<DirectCompStatus>(query.Status, true, out var s) ? s : null;
        var rows = await reader.List(query.TenantId, new DirectCompPageRequest(query.PlayerId, status, query.BeforeAt, query.BeforeId, take), ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new DirectCompPage(
            page.Select(c => new DirectCompView(
                c.Id, c.PlayerId, c.Kind.ToString(), c.Amount.Currency, c.Amount.Amount, c.TryRate, c.TryAmount, c.Description, c.Status.ToString(),
                c.RequestedAt, c.RequestedBy.Value, c.Decision?.DecidedBy?.Value, c.Decision?.DecidedAt)).ToList(),
            more ? page[^1].RequestedAt : null,
            more ? page[^1].Id : null);
    }
}
