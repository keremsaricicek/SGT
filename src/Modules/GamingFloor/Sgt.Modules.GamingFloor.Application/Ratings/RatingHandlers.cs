using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Contracts;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Ratings;

/// <summary>Seat (1-12) ve OpeningChips isteğe bağlıdır (Spec 027 KK7).</summary>
public sealed record StartRatingCommand(
    TenantId TenantId, Guid TableId, Guid PlayerId, AuditContext Audit, int? Seat = null, decimal OpeningChips = 0m, string? DeviceKey = null);

/// <summary>
/// Başlangıç chip'i (OpeningChips) sıfırdan büyükse değer bildirir: yalnız kayıtlı cihazdan, cihaz sırrıyla (DeviceGate, Finans denetimi F8) başlatılabilir.
/// Chip'siz başlatma (masa başı oturtma) cihaz kapısına takılmaz.
/// </summary>
public sealed class DeviceGatedStartRatingHandler(Devices.DeviceGate gate, StartRatingHandler inner) : ICommandHandler<StartRatingCommand, Guid>
{
    public async Task<Result<Guid>> Handle(StartRatingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.OpeningChips > 0m)
        {
            var device = await gate.Ensure(command.TenantId, command.Audit, command.DeviceKey, ct);
            if (device.IsFailure)
            {
                return device.Error;
            }
        }

        return await inner.Handle(command, ct);
    }
}

/// <summary>Rating başlatır (Spec 007 KK3).</summary>
public sealed class StartRatingHandler(
    ITableRepository tables, IRatingRepository ratings, IPlayerStatusQuery players, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<StartRatingCommand, Guid>
{
    public async Task<Result<Guid>> Handle(StartRatingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var table = await tables.Get(command.TenantId, command.TableId, ct);
        if (table is null)
        {
            return FloorErrors.TableNotFound;
        }

        if (!table.IsOpen)
        {
            return FloorErrors.TableNotOpen;
        }

        if (command.Seat is < 1 or > 12)
        {
            return FloorErrors.InvalidSeat;
        }

        if (command.OpeningChips < 0 || decimal.Round(command.OpeningChips, 2) != command.OpeningChips)
        {
            return FloorErrors.InvalidChipAmount;
        }

        var player = await players.GetStatus(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return FloorErrors.PlayerNotFound;
        }

        if (player.IsRestricted)
        {
            return FloorErrors.PlayerRestricted;
        }

        if (await ratings.RunningForPlayer(command.TenantId, command.PlayerId, ct) is not null)
        {
            return FloorErrors.PlayerAlreadyRated;
        }

        if (command.Seat is { } seat && await ratings.SeatTaken(command.TenantId, table.Id, seat, ct))
        {
            return FloorErrors.SeatTaken;
        }

        var rating = Rating.Start(Guid.NewGuid(), table, command.PlayerId, command.Audit, clock.UtcNow, command.Seat, command.OpeningChips);
        ratings.Add(rating);
        await unitOfWork.Commit(ct);
        return rating.Id;
    }
}

public sealed record FinishRatingCommand(TenantId TenantId, Guid RatingId, decimal AverageBet, decimal? PlayerResult, AuditContext Audit);

/// <summary>Rating'i bitirir, teorik kazancı hesaplar (Spec 007 KK4–KK5).</summary>
public sealed class FinishRatingHandler(ITableRepository tables, IRatingRepository ratings, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<FinishRatingCommand>
{
    public async Task<Result> Handle(FinishRatingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var rating = await ratings.Get(command.TenantId, command.RatingId, ct);
        var table = rating is null ? null : await tables.Get(command.TenantId, rating.TableId, ct);
        if (rating is null || table is null)
        {
            return FloorErrors.RatingNotFound;
        }

        var result = rating.Finish(table, command.AverageBet, command.PlayerResult, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record CorrectRatingCommand(TenantId TenantId, Guid RatingId, decimal AverageBet, decimal? PlayerResult, AuditContext Audit);

/// <summary>Bitmiş rating'i düzeltir; eski değerler korunur (Spec 007 KK6).</summary>
public sealed class CorrectRatingHandler(ITableRepository tables, IRatingRepository ratings, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CorrectRatingCommand>
{
    public async Task<Result> Handle(CorrectRatingCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var rating = await ratings.Get(command.TenantId, command.RatingId, ct);
        var table = rating is null ? null : await tables.Get(command.TenantId, rating.TableId, ct);
        if (rating is null || table is null)
        {
            return FloorErrors.RatingNotFound;
        }

        var result = rating.Correct(table, command.AverageBet, command.PlayerResult, command.Audit, clock.UtcNow);
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Oyuncunun şu an hangi masada olduğu (Spec 007 KK7).</summary>
public sealed class PlayerLocationQuery(IRatingRepository ratings) : IPlayerLocationQuery
{
    public async Task<PlayerLocationDto?> CurrentLocation(TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var rating = await ratings.RunningForPlayer(tenantId, playerId, ct);
        return rating is null ? null : new PlayerLocationDto(playerId, rating.TableCode, rating.StartedAt);
    }
}

public sealed record ListRunningRatingsQuery(TenantId TenantId, Guid? TableId);

/// <summary>PlayerNumber oyuncu modülünden gelir (ör. P000001); kişisel veri içermez.</summary>
public sealed record RunningRatingView(Guid RatingId, Guid PlayerId, string? PlayerNumber, Guid TableId, string TableCode, DateTimeOffset StartedAt);

/// <summary>Süren rating'ler (pit ekranı ve Windows istemcisi yeniden açıldığında).</summary>
public sealed class ListRunningRatingsHandler(IRatingRepository ratings, IPlayerStatusQuery players)
    : IQueryHandler<ListRunningRatingsQuery, IReadOnlyList<RunningRatingView>>
{
    public async Task<IReadOnlyList<RunningRatingView>> Handle(ListRunningRatingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var running = await ratings.Running(query.TenantId, query.TableId, ct);
        var statuses = await players.GetStatuses(query.TenantId, running.Select(r => r.PlayerId).ToList(), ct);
        return running.Select(r => new RunningRatingView(r.Id, r.PlayerId, statuses.GetValueOrDefault(r.PlayerId)?.PlayerNumber, r.TableId, r.TableCode, r.StartedAt)).ToList();
    }
}
