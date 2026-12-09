using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Application.Ports;
using Sgt.Modules.CasinoPlayer.Domain;

namespace Sgt.Modules.CasinoPlayer.Application.Preferences;

public sealed record PreferencesView(string? Drink, string? Table, string? Dealer, string Smoking, string? Notes);

public sealed record GetPlayerPreferencesQuery(TenantId TenantId, PlayerId PlayerId);

public sealed class GetPlayerPreferencesHandler(IPlayerRepository players) : IQueryHandler<GetPlayerPreferencesQuery, Result<PreferencesView>>
{
    public async Task<Result<PreferencesView>> Handle(GetPlayerPreferencesQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var player = await players.Get(query.TenantId, query.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var p = player.Preferences;
        return new PreferencesView(p.Drink, p.Table, p.Dealer, p.Smoking.ToString(), p.Notes);
    }
}

public sealed record UpdatePlayerPreferencesCommand(TenantId TenantId, PlayerId PlayerId, PlayerPreferences Preferences, AuditContext Audit);

public sealed class UpdatePlayerPreferencesHandler(IPlayerRepository players, IPlayerUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<UpdatePlayerPreferencesCommand>
{
    public async Task<Result> Handle(UpdatePlayerPreferencesCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var player = await players.Get(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return PlayerErrors.PlayerNotFound;
        }

        var result = player.UpdatePreferences(command.Preferences, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}
