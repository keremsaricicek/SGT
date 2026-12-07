using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.Slot.Application.Ports;
using Sgt.Modules.Slot.Contracts;
using Sgt.Modules.Slot.Domain;

namespace Sgt.Modules.Slot.Application.Sessions;

public sealed record CardInCommand(TenantId TenantId, Guid SessionId, string AssetNumber, Guid PlayerId, AuditContext Audit);

/// <summary>
/// Kart takıldı: oturum açılır, makinenin son sayaçları başlangıç olarak saklanır. Kısıtlı oyuncuya oturum (puan kazanımı) açılmaz.
/// Makinede ve oyuncuda aynı anda en çok bir açık oturum. SessionId idempotency anahtarıdır.
/// </summary>
public sealed class CardInHandler(
    ISlotMachineRepository machines, ISlotSessionRepository sessions, IPlayerStatusQuery players, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CardInCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CardInCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var machine = await machines.GetByAsset(command.TenantId, command.AssetNumber ?? string.Empty, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        if (await sessions.Get(command.TenantId, command.SessionId, ct) is { } existing)
        {
            return existing.MachineId == machine.Id && existing.PlayerId == command.PlayerId ? existing.Id : SlotErrors.DuplicateRequestMismatch;
        }

        var player = await players.GetStatus(command.TenantId, command.PlayerId, ct);
        if (player is null)
        {
            return SlotErrors.PlayerNotFound;
        }

        if (player.IsRestricted)
        {
            return SlotErrors.PlayerRestricted;
        }

        if (await sessions.MachineHasOpen(command.TenantId, machine.Id, ct))
        {
            return SlotErrors.MachineHasOpenSession;
        }

        if (await sessions.PlayerHasOpen(command.TenantId, command.PlayerId, ct))
        {
            return SlotErrors.PlayerHasOpenSession;
        }

        var now = clock.UtcNow;
        var started = SlotSession.Start(command.SessionId, machine, command.PlayerId, command.Audit, now);
        if (started.IsFailure)
        {
            return started.Error;
        }

        sessions.Add(started.Value);
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "CardIn", $"{machine.AssetNumber} {started.Value.Id}", now));
        await unitOfWork.Commit(ct);
        return started.Value.Id;
    }
}

public sealed record CardOutCommand(TenantId TenantId, Guid SessionId, AuditContext Audit);

/// <summary>
/// Kart çıkarıldı: oturum kapanır, sayaç farkı (oynanan, kazanç, oyun) ve teorik kazanç <see cref="SlotSessionEndedV1"/> ile yayımlanır
/// (Loyalty slot puanını mevcut kural motoruyla, SessionId anahtarıyla idempotent hesaplar). Zaten kapalı oturum tekrarı etkisizdir.
/// </summary>
public sealed class CardOutHandler(ISlotMachineRepository machines, ISlotSessionRepository sessions, ISlotOutbox outbox, ISlotUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CardOutCommand>
{
    public async Task<Result> Handle(CardOutCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var session = await sessions.Get(command.TenantId, command.SessionId, ct);
        if (session is null)
        {
            return SlotErrors.SessionNotFound;
        }

        if (!session.IsOpen)
        {
            return Result.Success();
        }

        var machine = await machines.Get(command.TenantId, session.MachineId, ct);
        if (machine is null)
        {
            return SlotErrors.MachineNotFound;
        }

        var now = clock.UtcNow;
        var ended = session.End(machine, command.Audit, now);
        if (ended.IsFailure)
        {
            return ended.Error;
        }

        var d = ended.Value.Delta;
        sessions.Update(session);
        outbox.Add(new SlotSessionEndedV1(
            Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, session.Id, session.PlayerId, session.AssetNumber, session.Currency,
            d.CoinIn, d.CoinOut, d.Jackpot, d.GamesPlayed, ended.Value.TheoreticalWin, session.StartedAt, now));
        outbox.Add(SlotAuditEvents.Change(command.TenantId, command.Audit, "CardOut", $"{session.AssetNumber} {session.Id}", now));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListSessionsQuery(TenantId TenantId, bool OpenOnly, Guid? PlayerId, int Take = 100);

public sealed record SlotSessionView(
    Guid SessionId, Guid PlayerId, string AssetNumber, string Currency, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, decimal? CoinIn, decimal? CoinOut,
    decimal? Jackpot, long? GamesPlayed, decimal? TheoreticalWin);

public sealed class ListSessionsHandler(ISlotSessionRepository sessions) : IQueryHandler<ListSessionsQuery, IReadOnlyList<SlotSessionView>>
{
    public async Task<IReadOnlyList<SlotSessionView>> Handle(ListSessionsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await sessions.List(query.TenantId, query.OpenOnly, query.PlayerId, Math.Clamp(query.Take, 1, 200), ct))
            .Select(s =>
            {
                var r = s.Result;
                return new SlotSessionView(
                    s.Id, s.PlayerId, s.AssetNumber, s.Currency, s.StartedAt, s.EndedAt, r?.Delta.CoinIn, r?.Delta.CoinOut, r?.Delta.Jackpot, r?.Delta.GamesPlayed,
                    r?.TheoreticalWin);
            }).ToList();
    }
}
