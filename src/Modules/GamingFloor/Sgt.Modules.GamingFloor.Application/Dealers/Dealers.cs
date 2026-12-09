using Sgt.BuildingBlocks;
using Sgt.Modules.CasinoPlayer.Contracts;
using Sgt.Modules.GamingFloor.Application.Ports;
using Sgt.Modules.GamingFloor.Domain;

namespace Sgt.Modules.GamingFloor.Application.Dealers;

public interface IDealerAssignmentRepository
{
    /// <summary>İzlenen kayıt döner; End sonrası <see cref="Update"/> bitiş zamanını yazar.</summary>
    Task<DealerAssignment?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<DealerAssignment?> OpenForTable(TenantId tenantId, Guid tableId, CancellationToken ct);

    Task<DealerAssignment?> OpenForDealer(TenantId tenantId, Guid dealerId, CancellationToken ct);

    /// <summary>Yeniden eskiye; filtre SQL'de, Take kadar. [from, to) başlangıç zamanına göre.</summary>
    Task<IReadOnlyList<DealerAssignment>> List(TenantId tenantId, Guid? tableId, bool openOnly, DateTimeOffset? from, DateTimeOffset? to, int take, CancellationToken ct);

    void Add(DealerAssignment assignment);

    void Update(DealerAssignment assignment);
}

/// <summary>AssignmentId istemci idempotency anahtarıdır. Dealer kodu personel kısa kodudur; kişisel veri yazılmaz.</summary>
public sealed record AssignDealerCommand(TenantId TenantId, Guid AssignmentId, Guid TableId, Guid DealerId, string DealerCode, AuditContext Audit);

/// <summary>
/// Dealer'ı masaya atar (rotasyon). Masadaki mevcut atama ve dealer'ın başka masadaki açık ataması önce kapatılır; aynı dealer zaten bu masadaysa mevcut atama döner.
/// Eşzamanlı çakışma kısmi benzersiz dizinle 409 olur.
/// </summary>
public sealed class AssignDealerHandler(
    IDealerAssignmentRepository assignments, ITableRepository tables, IFloorEvents events, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<AssignDealerCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AssignDealerCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await assignments.Get(command.TenantId, command.AssignmentId, ct) is { } existing)
        {
            return existing.SameRequest(command.TableId, command.DealerId, command.DealerCode) ? existing.Id : FloorErrors.DuplicateRequestMismatch;
        }

        var table = await tables.Get(command.TenantId, command.TableId, ct);
        if (table is null)
        {
            return FloorErrors.TableNotFound;
        }

        var now = clock.UtcNow;
        var assignment = DealerAssignment.Start(command.AssignmentId, table, command.DealerId, command.DealerCode, command.Audit, now);
        if (assignment.IsFailure)
        {
            return assignment.Error;
        }

        var atTable = await assignments.OpenForTable(command.TenantId, table.Id, ct);
        if (atTable is not null && atTable.DealerId == command.DealerId)
        {
            return atTable.Id;
        }

        var released = Release(command.TenantId, atTable, command.Audit, now);
        released |= Release(command.TenantId, await assignments.OpenForDealer(command.TenantId, command.DealerId, ct), command.Audit, now);
        try
        {
            if (released)
            {
                // Kısmi benzersiz dizinler UPDATE/INSERT sırasına duyarlıdır: önce bitişler yazılır, sonra yeni atama.
                await unitOfWork.Commit(ct);
            }
        }
        catch (ConcurrencyConflictException)
        {
            return Conflict;
        }

        assignments.Add(assignment.Value);
        events.Publish(command.TenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DealerAssigned, $"{table.Code} {assignment.Value.DealerCode}", command.Audit, now));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return Conflict;
        }

        return assignment.Value.Id;
    }

    private static readonly Error Conflict = new("Floor.Dealer.Conflict", "Atama aynı anda değişti; isteği tekrarlayın.", ErrorKind.Conflict);

    private bool Release(TenantId tenantId, DealerAssignment? open, AuditContext audit, DateTimeOffset now)
    {
        if (open is null || !open.End(now))
        {
            return false;
        }

        assignments.Update(open);
        events.Publish(tenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DealerReleased, $"{open.TableCode} {open.DealerCode}", audit, now));
        return true;
    }
}

public sealed record EndDealerAssignmentCommand(TenantId TenantId, Guid AssignmentId, AuditContext Audit);

public sealed class EndDealerAssignmentHandler(IDealerAssignmentRepository assignments, IFloorEvents events, IFloorUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<EndDealerAssignmentCommand>
{
    public async Task<Result> Handle(EndDealerAssignmentCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var assignment = await assignments.Get(command.TenantId, command.AssignmentId, ct);
        if (assignment is null)
        {
            return DealerErrors.AssignmentNotFound;
        }

        var now = clock.UtcNow;
        if (!assignment.End(now))
        {
            return Result.Success();
        }

        assignments.Update(assignment);
        events.Publish(command.TenantId, new FloorChange(Guid.NewGuid(), FloorChangeKind.DealerReleased, $"{assignment.TableCode} {assignment.DealerCode}", command.Audit, now));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record DealerAssignmentView(Guid AssignmentId, Guid TableId, string TableCode, Guid DealerId, string DealerCode, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);

public sealed record ListDealerAssignmentsQuery(TenantId TenantId, Guid? TableId, bool OpenOnly, DateTimeOffset? From, DateTimeOffset? To, int Take = 100);

public sealed class ListDealerAssignmentsHandler(IDealerAssignmentRepository assignments) : IQueryHandler<ListDealerAssignmentsQuery, IReadOnlyList<DealerAssignmentView>>
{
    public async Task<IReadOnlyList<DealerAssignmentView>> Handle(ListDealerAssignmentsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return (await assignments.List(query.TenantId, query.TableId, query.OpenOnly, query.From, query.To, Math.Clamp(query.Take, 1, 200), ct))
            .Select(a => new DealerAssignmentView(a.Id, a.TableId, a.TableCode, a.DealerId, a.DealerCode, a.StartedAt, a.EndedAt)).ToList();
    }
}

/// <summary>Oyuncu konumu: masa, koltuk ve ne zamandan beri; kişisel veri yok (oyuncu numarası ve kimlik).</summary>
public sealed record FloorLocationView(Guid PlayerId, string? PlayerNumber, Guid TableId, string TableCode, int? Seat, DateTimeOffset Since);

public sealed record ListFloorLocationsQuery(TenantId TenantId, Guid? TableId);

public sealed class ListFloorLocationsHandler(IRatingRepository ratings, IPlayerStatusQuery players) : IQueryHandler<ListFloorLocationsQuery, IReadOnlyList<FloorLocationView>>
{
    public async Task<IReadOnlyList<FloorLocationView>> Handle(ListFloorLocationsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var running = await ratings.Running(query.TenantId, query.TableId, ct);
        var statuses = await players.GetStatuses(query.TenantId, running.Select(r => r.PlayerId).ToList(), ct);
        return running.OrderBy(r => r.TableCode, StringComparer.Ordinal).ThenBy(r => r.Seat)
            .Select(r => new FloorLocationView(r.PlayerId, statuses.GetValueOrDefault(r.PlayerId)?.PlayerNumber, r.TableId, r.TableCode, r.Seat, r.StartedAt)).ToList();
    }
}
