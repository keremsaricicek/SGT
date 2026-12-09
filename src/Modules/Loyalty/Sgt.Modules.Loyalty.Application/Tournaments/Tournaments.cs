using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Identity.Contracts;
using Sgt.Modules.Loyalty.Application.Ports;
using Sgt.Modules.Loyalty.Application.Promotions;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Loyalty.Domain;

namespace Sgt.Modules.Loyalty.Application.Tournaments;

internal static class TournamentEvents
{
    public static TournamentChangedV1 Change(Tournament t, AuditContext audit, DateTimeOffset at, string change, Guid? playerId = null) =>
        new(Guid.NewGuid(), audit.CorrelationId, at, t.TenantId, audit, t.Id, change, playerId);
}

/// <summary>TournamentId idempotency anahtarıdır. PrizePercents: 1., 2., 3.… yer yüzdeleri (toplam ≤ 100). Ad serbest metindir: kişisel veri yazılmaz.</summary>
public sealed record DefineTournamentCommand(
    TenantId TenantId, Guid TournamentId, string Name, decimal EntryFee, string Currency, int MaxPlayers, IReadOnlyList<decimal> PrizePercents, AuditContext Audit);

public sealed class DefineTournamentHandler(ITournamentRepository tournaments, PromoEligibility clock, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<DefineTournamentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(DefineTournamentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await tournaments.Get(command.TenantId, command.TournamentId, ct) is { } existing)
        {
            return existing.SameDefinition(command.Name, command.EntryFee, command.Currency, command.MaxPlayers, command.PrizePercents) ? existing.Id : LoyaltyErrors.DuplicateRequestMismatch;
        }

        var now = clock.Now;
        var t = Tournament.Define(command.TournamentId, command.TenantId, command.Name, command.EntryFee, command.Currency, command.MaxPlayers, command.PrizePercents, now);
        if (t.IsFailure)
        {
            return t.Error;
        }

        tournaments.Add(t.Value);
        outbox.Add(TournamentEvents.Change(t.Value, command.Audit, now, "Defined"));
        await unitOfWork.Commit(ct);
        return t.Value.Id;
    }
}

/// <summary>RegistrationId idempotency anahtarıdır. Kısıtlı oyuncu kaydolamaz; giriş ücreti tahsilatı olayla kasaya iletilir.</summary>
public sealed record RegisterTournamentCommand(TenantId TenantId, Guid TournamentId, Guid RegistrationId, Guid PlayerId, AuditContext Audit);

public sealed class RegisterTournamentHandler(ITournamentRepository tournaments, PromoEligibility eligibility, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<RegisterTournamentCommand, Guid>
{
    public async Task<Result<Guid>> Handle(RegisterTournamentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var t = await tournaments.Get(command.TenantId, command.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        if (t.FindEntry(command.RegistrationId) is { } existing)
        {
            return existing.PlayerId == command.PlayerId ? existing.RegistrationId : LoyaltyErrors.DuplicateRequestMismatch;
        }

        var player = await eligibility.PlayerCanReceiveValue(command.TenantId, command.PlayerId, ct);
        if (player.IsFailure)
        {
            return player.Error;
        }

        var now = eligibility.Now;
        var entry = t.Register(command.RegistrationId, command.PlayerId, now);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        tournaments.Update(t);
        outbox.Add(TournamentEvents.Change(t, command.Audit, now, "Registered", command.PlayerId));
        if (t.EntryFee.Amount > 0)
        {
            outbox.Add(new TournamentEntryFeeCollectedV1(
                Guid.NewGuid(), command.Audit.CorrelationId, now, t.TenantId, command.Audit, t.Id, command.RegistrationId, command.PlayerId, t.EntryFee.Currency, t.EntryFee.Amount));
        }

        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return Conflict;
        }

        return command.RegistrationId;
    }

    private static readonly Error Conflict = new("Loyalty.Tournament.Conflict", "Turnuva aynı anda değişti; isteği tekrarlayın.", ErrorKind.Conflict);
}

public sealed record WithdrawTournamentCommand(TenantId TenantId, Guid TournamentId, Guid PlayerId, AuditContext Audit);

/// <summary>Başlamadan önce geri çekilme; ücret iade olayı üretir. Zaten çekilmişse (aktif kayıt yok) 404 NotRegistered.</summary>
public sealed class WithdrawTournamentHandler(ITournamentRepository tournaments, PromoEligibility clock, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<WithdrawTournamentCommand>
{
    public async Task<Result> Handle(WithdrawTournamentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var t = await tournaments.Get(command.TenantId, command.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        var now = clock.Now;
        var entry = t.Withdraw(command.PlayerId, now);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        tournaments.Update(t);
        outbox.Add(TournamentEvents.Change(t, command.Audit, now, "Withdrawn", command.PlayerId));
        if (t.EntryFee.Amount > 0)
        {
            outbox.Add(new TournamentEntryFeeRefundedV1(
                Guid.NewGuid(), command.Audit.CorrelationId, now, t.TenantId, command.Audit, t.Id, entry.Value.RegistrationId, command.PlayerId, t.EntryFee.Currency, t.EntryFee.Amount));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record StartTournamentCommand(TenantId TenantId, Guid TournamentId, AuditContext Audit);

public sealed class StartTournamentHandler(ITournamentRepository tournaments, PromoEligibility clock, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<StartTournamentCommand>
{
    public async Task<Result> Handle(StartTournamentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var t = await tournaments.Get(command.TenantId, command.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        var started = t.Start();
        if (started.IsFailure)
        {
            return started;
        }

        tournaments.Update(t);
        outbox.Add(TournamentEvents.Change(t, command.Audit, clock.Now, "Started"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record SetScoreCommand(TenantId TenantId, Guid TournamentId, Guid PlayerId, decimal Score, AuditContext Audit);

/// <summary>Oyuncunun güncel puanını yazar (tek güncel değer; geçmiş denetim olaylarındadır).</summary>
public sealed class SetScoreHandler(ITournamentRepository tournaments, PromoEligibility clock, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<SetScoreCommand>
{
    public async Task<Result> Handle(SetScoreCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var t = await tournaments.Get(command.TenantId, command.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        var set = t.SetScore(command.PlayerId, command.Score);
        if (set.IsFailure)
        {
            return set;
        }

        tournaments.Update(t);
        outbox.Add(TournamentEvents.Change(t, command.Audit, clock.Now, $"Score {command.Score}", command.PlayerId));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record RequestFinishCommand(TenantId TenantId, Guid TournamentId, AuditContext Audit);

public sealed class RequestFinishHandler(ITournamentRepository tournaments, PromoEligibility clock, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<RequestFinishCommand>
{
    public async Task<Result> Handle(RequestFinishCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var t = await tournaments.Get(command.TenantId, command.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        var requested = t.RequestFinish(command.Audit.Actor);
        if (requested.IsFailure)
        {
            return requested;
        }

        tournaments.Update(t);
        outbox.Add(TournamentEvents.Change(t, command.Audit, clock.Now, "FinishRequested"));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record DecideFinishCommand(TenantId TenantId, Guid TournamentId, bool Approve, AuditContext Audit);

/// <summary>Bitiş kararı (dört göz: isteyen ≠ onaylayan). Onayda ödüller yer başına olayla yayımlanır; ikinci karar AlreadyDecided/WrongState.</summary>
public sealed class DecideFinishHandler(ITournamentRepository tournaments, PromoEligibility clock, ILoyaltyOutbox outbox, ILoyaltyUnitOfWork unitOfWork)
    : ICommandHandler<DecideFinishCommand>
{
    public async Task<Result> Handle(DecideFinishCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var t = await tournaments.Get(command.TenantId, command.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        var now = clock.Now;
        if (command.Approve)
        {
            // Ödül kazananlarının uygunluğu onay anında yeniden okunur: kısıtlı oyuncuya ödül çıkmaz; onaylayan reddedebilir.
            foreach (var winner in t.Standings().Take(t.PrizePercents.Count))
            {
                var eligible = await clock.PlayerCanReceiveValue(command.TenantId, winner.PlayerId, ct);
                if (eligible.IsFailure)
                {
                    return eligible;
                }
            }
        }

        var decided = t.DecideFinish(command.Audit.Actor, command.Approve, now);
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        tournaments.Update(t);
        outbox.Add(TournamentEvents.Change(t, command.Audit, now, command.Approve ? "Finished" : "FinishRejected"));
        foreach (var prize in decided.Value)
        {
            outbox.Add(new TournamentPrizeAwardedV1(
                Guid.NewGuid(), command.Audit.CorrelationId, now, t.TenantId, command.Audit, t.Id, prize.Place, prize.PlayerId, t.EntryFee.Currency, prize.Amount));
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record TournamentView(Guid Id, string Name, string Currency, decimal EntryFee, int MaxPlayers, IReadOnlyList<decimal> PrizePercents, string Status, int Registered, decimal PrizePool, Guid? FinishRequestedBy, string? FinishRequestedByName);

public sealed record ListTournamentsQuery(TenantId TenantId, string? Status, int Take = 100);

public sealed class ListTournamentsHandler(ITournamentRepository tournaments, IUserNameQuery userNames) : IQueryHandler<ListTournamentsQuery, IReadOnlyList<TournamentView>>
{
    public async Task<IReadOnlyList<TournamentView>> Handle(ListTournamentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        TournamentStatus? status = Enum.TryParse<TournamentStatus>(query.Status, true, out var s) ? s : null;
        var rows = await tournaments.List(query.TenantId, status, Math.Clamp(query.Take, 1, 200), ct);
        var names = await userNames.DisplayNames(query.TenantId, rows.Where(t => t.Finish is not null).Select(t => t.Finish!.RequestedBy.Value).Distinct().ToList(), ct);
        return rows.Select(t => new TournamentView(
            t.Id, t.Name, t.EntryFee.Currency, t.EntryFee.Amount, t.MaxPlayers, t.PrizePercents, t.Status.ToString(), t.ActiveCount, t.PrizePool.Amount,
            t.Finish?.RequestedBy.Value, t.Finish is null ? null : names.GetValueOrDefault(t.Finish.RequestedBy.Value))).ToList();
    }
}

/// <summary>PlayerNumber/PlayerName: kişisel veri minimumu (oyuncu no + "Ad S.").</summary>
public sealed record StandingView(int Place, Guid PlayerId, decimal Score, decimal? Prize, string? PlayerNumber, string? PlayerName);

public sealed record StandingsQuery(TenantId TenantId, Guid TournamentId);

/// <summary>Sıralama; bitmiş turnuvada kesinleşen ödül yanında gösterilir.</summary>
public sealed class StandingsHandler(ITournamentRepository tournaments, IPlayerNameQuery playerNames) : IQueryHandler<StandingsQuery, Result<IReadOnlyList<StandingView>>>
{
    public async Task<Result<IReadOnlyList<StandingView>>> Handle(StandingsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var t = await tournaments.Get(query.TenantId, query.TournamentId, ct);
        if (t is null)
        {
            return TournamentErrors.NotFound;
        }

        var standings = t.Standings().ToList();
        var names = await playerNames.Names(query.TenantId, standings.Select(s => s.PlayerId).Distinct().ToList(), ct);
        IReadOnlyList<StandingView> rows = standings.Select(s => new StandingView(
            s.Place, s.PlayerId, s.Score, t.Prizes.FirstOrDefault(p => p.Place == s.Place)?.Amount,
            names.GetValueOrDefault(s.PlayerId)?.PlayerNumber, names.GetValueOrDefault(s.PlayerId)?.DisplayName)).ToList();
        return Result.Success(rows);
    }
}
