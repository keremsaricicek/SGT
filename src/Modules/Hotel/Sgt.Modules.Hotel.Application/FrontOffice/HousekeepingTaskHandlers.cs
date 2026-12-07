using Sgt.BuildingBlocks;
using Sgt.Modules.Hotel.Application.Ports;
using Sgt.Modules.Hotel.Domain;

namespace Sgt.Modules.Hotel.Application.FrontOffice;

/// <summary>TaskId idempotency anahtarıdır. Kind: Cleaning, Inspection, Turndown, DeepClean. Notta kişisel/sağlık verisi yazılmaz.</summary>
public sealed record AssignTaskCommand(TenantId TenantId, Guid TaskId, Guid RoomId, Guid AssignedTo, string Kind, string? Note, AuditContext Audit);

public sealed class AssignTaskHandler(IHousekeepingTaskRepository tasks, IRoomRepository rooms, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<AssignTaskCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AssignTaskCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.TryParse<HousekeepingTaskKind>(command.Kind, true, out var kind))
        {
            return HotelErrors.TaskInvalid;
        }

        if (await tasks.Get(command.TenantId, command.TaskId, ct) is { } existing)
        {
            return existing.Matches(command.RoomId, new UserId(command.AssignedTo), kind, command.Note) ? existing.Id : HotelErrors.DuplicateRequestMismatch;
        }

        var room = await rooms.Get(command.TenantId, command.RoomId, ct);
        if (room is null)
        {
            return HotelErrors.RoomNotFound;
        }

        var task = HousekeepingTask.Assign(command.TaskId, command.TenantId, room, new UserId(command.AssignedTo), kind, command.Note, command.Audit, clock.UtcNow);
        if (task.IsFailure)
        {
            return task.Error;
        }

        tasks.Add(task.Value);
        await unitOfWork.Commit(ct);
        return task.Value.Id;
    }
}

public enum TaskAction
{
    Start,
    Complete,
    Cancel,
}

public sealed record TaskTransitionCommand(TenantId TenantId, Guid TaskId, TaskAction Action, AuditContext Audit);

/// <summary>Başlat/tamamla/iptal. Aynı duruma tekrar istek etkisizdir (Tamamla'da Done, İptal'de Cancelled).</summary>
public sealed class TaskTransitionHandler(IHousekeepingTaskRepository tasks, IClock clock, IHotelUnitOfWork unitOfWork) : ICommandHandler<TaskTransitionCommand>
{
    public async Task<Result> Handle(TaskTransitionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var task = await tasks.Get(command.TenantId, command.TaskId, ct);
        if (task is null)
        {
            return HotelErrors.TaskNotFound;
        }

        var now = clock.UtcNow;
        if ((command.Action == TaskAction.Complete && task.Status == HousekeepingTaskStatus.Done)
            || (command.Action == TaskAction.Cancel && task.Status == HousekeepingTaskStatus.Cancelled)
            || (command.Action == TaskAction.Start && task.Status == HousekeepingTaskStatus.InProgress))
        {
            return Result.Success();
        }

        var result = command.Action switch
        {
            TaskAction.Start => task.Start(command.Audit, now),
            TaskAction.Complete => task.Complete(command.Audit, now),
            TaskAction.Cancel => task.Cancel(command.Audit, now),
            _ => HotelErrors.TaskTransitionInvalid,
        };
        if (result.IsFailure)
        {
            return result;
        }

        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

public sealed record ListTasksQuery(TenantId TenantId, string? Status, Guid? AssignedTo, Guid? RoomId, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record HousekeepingTaskView(
    Guid Id, Guid RoomId, Guid AssignedTo, string Kind, string? Note, string Status, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);

public sealed record HousekeepingTaskPage(IReadOnlyList<HousekeepingTaskView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed class ListTasksHandler(IHousekeepingTaskRepository tasks) : IQueryHandler<ListTasksQuery, HousekeepingTaskPage>
{
    private const int MaxTake = 100;

    public async Task<HousekeepingTaskPage> Handle(ListTasksQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        HousekeepingTaskStatus? status = Enum.TryParse<HousekeepingTaskStatus>(query.Status, true, out var s) ? s : null;
        var rows = await tasks.List(query.TenantId, status, query.AssignedTo, query.RoomId, query.BeforeAt, query.BeforeId, take, ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new HousekeepingTaskPage(
            page.Select(t => new HousekeepingTaskView(t.Id, t.RoomId, t.AssignedTo.Value, t.Kind.ToString(), t.Note, t.Status.ToString(), t.CreatedBy.Value, t.CreatedAt, t.CompletedAt)).ToList(),
            more ? page[^1].CreatedAt : null, more ? page[^1].Id : null);
    }
}

public sealed record RoomStatusQuery(TenantId TenantId, Guid? RoomTypeId);

/// <summary>Occupancy: Occupied (girişli konaklama var) veya Vacant. DueOut: bugün çıkış günü olan dolu oda. OpenTasks: açık kat hizmetleri görevi.</summary>
public sealed record RoomStatusRow(Guid RoomId, string Number, int Floor, Guid RoomTypeId, bool Active, string Housekeeping, string Occupancy, Guid? ReservationId, bool DueOut, int OpenTasks);

public sealed record RoomStatusReport(DateOnly Date, int Total, int Occupied, int Vacant, int Dirty, int Cleaning, int Clean, int Inspected, int OutOfOrder, IReadOnlyList<RoomStatusRow> Rooms);

/// <summary>Oda durum raporu (Spec 074): oda başına temizlik durumu + doluluk + açık görev; üç sorgu (oda, girişli konaklama, görev sayısı), satır başına sorgu yok.</summary>
public sealed class RoomStatusHandler(IRoomRepository rooms, IStayBoardQuery board, IHousekeepingTaskRepository tasks, IClock clock) : IQueryHandler<RoomStatusQuery, RoomStatusReport>
{
    public async Task<RoomStatusReport> Handle(RoomStatusQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var today = clock.LocalToday();
        var list = await rooms.List(query.TenantId, query.RoomTypeId, ct);
        var inHouse = (await board.InHouse(query.TenantId, ct)).GroupBy(h => h.RoomId).ToDictionary(g => g.Key, g => g.First());
        var open = await tasks.OpenCountsByRoom(query.TenantId, ct);
        var rows = list.Select(r =>
        {
            var stay = inHouse.GetValueOrDefault(r.Id);
            return new RoomStatusRow(
                r.Id, r.Number, r.Floor, r.RoomTypeId, r.Active, r.Status.ToString(), stay is null ? "Vacant" : "Occupied", stay?.ReservationId, stay is not null && stay.Departure <= today,
                open.GetValueOrDefault(r.Id));
        }).ToList();
        int Count(HousekeepingStatus s) => rows.Count(r => r.Housekeeping == s.ToString());
        return new RoomStatusReport(
            today, rows.Count, rows.Count(r => r.Occupancy == "Occupied"), rows.Count(r => r.Occupancy == "Vacant"), Count(HousekeepingStatus.Dirty), Count(HousekeepingStatus.Cleaning),
            Count(HousekeepingStatus.Clean), Count(HousekeepingStatus.Inspected), Count(HousekeepingStatus.OutOfOrder), rows);
    }
}
