using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.CasinoPlayer.Domain;
using Sgt.Modules.Identity.Contracts;

namespace Sgt.Modules.CasinoPlayer.Application.Hosts;

/// <summary>HostId null ise mevcut host kaldırılır.</summary>
public sealed record AssignPlayerHostCommand(TenantId TenantId, PlayerId PlayerId, UserId? HostId, AuditContext Audit);

/// <summary>Oyuncuya host atar veya kaldırır (Spec 020 KK3).</summary>
public sealed class AssignPlayerHostHandler(IPlayerRepository players, IPlayerUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<AssignPlayerHostCommand>
{
    public async Task<Result> Handle(AssignPlayerHostCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var player = await players.Get(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var result = player.AssignHost(command.HostId, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListHostPlayersQuery(TenantId TenantId, UserId HostId);

/// <summary>Host listesi satırı: yalnızca oyuncu no ve ad (Spec 020 KK4).</summary>
public sealed record HostPlayerView(Guid PlayerId, string PlayerNumber, string FirstName, string LastName);

public sealed class ListHostPlayersHandler(IPlayerRepository players) : IQueryHandler<ListHostPlayersQuery, IReadOnlyList<HostPlayerView>>
{
    public const int MaxResults = 200;

    public async Task<IReadOnlyList<HostPlayerView>> Handle(ListHostPlayersQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await players.ListByHost(query.TenantId, query.HostId, MaxResults, ct);
    }
}

/// <summary>Diğer modüller (ör. Loyalty host portföyü) için host'un oyuncuları.</summary>
public sealed class HostPortfolioQuery(IPlayerRepository players) : IHostPortfolioQuery
{
    public async Task<IReadOnlyList<HostPlayerDto>> PlayersOf(TenantId tenantId, Guid hostUserId, CancellationToken ct) =>
        (await players.ListByHost(tenantId, new UserId(hostUserId), ListHostPlayersHandler.MaxResults, ct))
        .Select(p => new HostPlayerDto(p.PlayerId, p.PlayerNumber))
        .ToList();
}

public sealed record GetPlayerHostQuery(TenantId TenantId, PlayerId PlayerId);

/// <summary>Oyuncunun hostu: host atanmamışsa HostUserId ve HostName null. HostName host personelin görünen adıdır (kullanıcı bulunamazsa null).</summary>
public sealed record PlayerHostView(Guid PlayerId, Guid? HostUserId, string? HostName);

/// <summary>Tek oyuncunun hostunu okur (Spec 020 KK3); oyuncu bulunamazsa PlayerNotFound.</summary>
public sealed class GetPlayerHostHandler(IPlayerRepository players, IUserNameQuery userNames) : IQueryHandler<GetPlayerHostQuery, Result<PlayerHostView>>
{
    public async Task<Result<PlayerHostView>> Handle(GetPlayerHostQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var player = await players.Get(query.TenantId, query.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        if (player.HostId is not { } host)
        {
            return new PlayerHostView(query.PlayerId.Value, null, null);
        }

        var names = await userNames.DisplayNames(query.TenantId, [host.Value], ct);
        return new PlayerHostView(query.PlayerId.Value, host.Value, names.GetValueOrDefault(host.Value));
    }
}
