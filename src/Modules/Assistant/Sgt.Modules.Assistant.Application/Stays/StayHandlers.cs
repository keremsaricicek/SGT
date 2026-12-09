using System.Globalization;
using Sgt.BuildingBlocks;
using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Contracts;
using Sgt.Modules.Assistant.Domain;
using Sgt.Modules.CasinoPlayer.Contracts;

namespace Sgt.Modules.Assistant.Application.Stays;

/// <summary>Konaklama talebi açar (Spec 050 KK1-KK2). RequestId istemcinin idempotency anahtarıdır; ViaAssistant talebin asistan önerisinden geldiğini işaretler.</summary>
public sealed record CreateStayRequestCommand(
    TenantId TenantId, Guid RequestId, Guid PlayerId, DateOnly CheckIn, DateOnly CheckOut, int Guests, string? Note, bool ViaAssistant, AuditContext Audit);

public sealed class CreateStayRequestHandler(IStayRequestRepository stays, IPlayerStatusQuery players, IAssistantOutbox outbox, IAssistantUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<CreateStayRequestCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateStayRequestCommand command, CancellationToken ct)
    {
        var staged = await Stage(command, ct);
        if (staged.IsFailure)
        {
            return staged;
        }

        await unitOfWork.Commit(ct);
        return staged;
    }

    /// <summary>Talebi ve olayını ekler ama commit etmez (asistan onay akışı kendi transaction'ında commit eder).</summary>
    public async Task<Result<Guid>> Stage(CreateStayRequestCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var existing = await stays.Get(command.TenantId, command.RequestId, ct);
        if (existing is not null)
        {
            return existing.IsSameRequest(command.PlayerId, command.CheckIn, command.CheckOut, command.Guests, command.Note)
                ? existing.Id
                : AssistantErrors.DuplicateKeyMismatch;
        }

        var at = clock.UtcNow;
        var stay = StayRequest.Open(
            command.RequestId, command.TenantId, command.PlayerId, command.CheckIn, command.CheckOut, command.Guests, command.Note, command.Audit, at,
            clock.LocalToday(), command.ViaAssistant);
        if (stay.IsFailure)
        {
            return stay.Error;
        }

        var allowed = await PlayerCheck.Allowed(players, command.TenantId, command.PlayerId, ct);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        stays.Add(stay.Value);
        outbox.Add(Changed(stay.Value, "Requested", command.Audit, at));
        return stay.Value.Id;
    }

    internal static StayRequestChangedV1 Changed(StayRequest s, string kind, AuditContext audit, DateTimeOffset at) =>
        new(Guid.NewGuid(), audit.CorrelationId, at, s.TenantId, audit, s.Id, s.PlayerId, kind, s.ViaAssistant);
}

/// <summary>Kısıtlı oyuncu değer veren işlem göremez (para kodu kontrol listesi); talepte ve onayda yeniden okunur (Spec 050 KK2).</summary>
internal static class PlayerCheck
{
    public static async Task<Result> Allowed(IPlayerStatusQuery players, TenantId tenantId, Guid playerId, CancellationToken ct)
    {
        var status = await players.GetStatus(tenantId, playerId, ct);
        return status is null ? AssistantErrors.PlayerNotFound : status.IsRestricted ? AssistantErrors.PlayerRestricted : Result.Success();
    }
}

/// <summary>Müdür onaylar veya reddeder; talebi açan karar veremez (dört göz). Onayda iş listesine iş ve Hotel için olay düşer (Spec 050 KK3-KK4).</summary>
public sealed record DecideStayRequestCommand(TenantId TenantId, Guid StayRequestId, bool Approve, AuditContext Audit);

public sealed class DecideStayRequestHandler(IStayRequestRepository stays, IPlayerStatusQuery players, IAssistantOutbox outbox, IAssistantUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<DecideStayRequestCommand>
{
    public async Task<Result> Handle(DecideStayRequestCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var stay = await stays.Get(command.TenantId, command.StayRequestId, ct);
        if (stay is null)
        {
            return AssistantErrors.StayNotFound;
        }

        var can = stay.Decision.CanDecide(command.Audit.Actor);
        if (can.IsFailure)
        {
            return can;
        }

        if (command.Approve)
        {
            var allowed = await PlayerCheck.Allowed(players, command.TenantId, stay.PlayerId, ct);
            if (allowed.IsFailure)
            {
                return allowed;
            }
        }

        var at = clock.UtcNow;
        var decided = stay.Decide(command.Approve, command.Audit, at);
        if (decided.IsFailure)
        {
            return decided;
        }

        WorkItem? item = null;
        if (command.Approve)
        {
            item = WorkItem.ForApprovedStay(stay, at);
            outbox.Add(new StayRequestApprovedV1(stay.Id, command.Audit.CorrelationId, at, stay.TenantId, stay.Id, stay.PlayerId, stay.CheckIn, stay.CheckOut, stay.Guests));
        }

        stays.SaveDecision(stay, item);
        outbox.Add(CreateStayRequestHandler.Changed(stay, command.Approve ? "Approved" : "Rejected", command.Audit, at));
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

/// <summary>Asistan işlem türü stay_request.create: parametrelerden talebi hazırlar (Spec 049 KK1, Spec 050).</summary>
public sealed class StayRequestActionExecutor(CreateStayRequestHandler create) : IActionExecutor
{
    public string Kind => ActionKinds.StayRequestCreate;

    public string RequiredPermission => "assistant.stay_requests:create";

    public Result Validate(IReadOnlyDictionary<string, string> parameters) => Parse(parameters).IsSuccess ? Result.Success() : AssistantErrors.InvalidActionParameters;

    public Task<Result<Guid>> Execute(ActionExecution execution, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(execution);
        var parsed = Parse(execution.Parameters);
        return parsed.IsFailure
            ? Task.FromResult<Result<Guid>>(parsed.Error)
            : create.Stage(
                new CreateStayRequestCommand(
                    execution.TenantId, execution.ProposalId, parsed.Value.PlayerId, parsed.Value.CheckIn, parsed.Value.CheckOut, parsed.Value.Guests,
                    parsed.Value.Note, true, execution.Audit),
                ct);
    }

    private static Result<(Guid PlayerId, DateOnly CheckIn, DateOnly CheckOut, int Guests, string? Note)> Parse(IReadOnlyDictionary<string, string> p) =>
        p.TryGetValue("playerId", out var player) && Guid.TryParse(player, out var playerId)
        && p.TryGetValue("checkIn", out var inRaw) && DateOnly.TryParseExact(inRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var checkIn)
        && p.TryGetValue("checkOut", out var outRaw) && DateOnly.TryParseExact(outRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var checkOut)
        && p.TryGetValue("guests", out var guestRaw) && int.TryParse(guestRaw, NumberStyles.None, CultureInfo.InvariantCulture, out var guests)
            ? (playerId, checkIn, checkOut, guests, p.GetValueOrDefault("note"))
            : AssistantErrors.InvalidActionParameters;
}

/// <summary>İmleç: (RequestedAt, Id) çiftinden önceki talepler; "ticks.guid" (Spec 050 KK8).</summary>
public sealed record ListStayRequestsQuery(TenantId TenantId, DecisionStatus? Status, string? Cursor, int Limit);

public sealed record StayRequestPage(IReadOnlyList<StayRequestView> Items, string? NextCursor);

public sealed class ListStayRequestsHandler(IStayRequestRepository stays) : IQueryHandler<ListStayRequestsQuery, StayRequestPage>
{
    public const int MaxLimit = 100;

    public async Task<StayRequestPage> Handle(ListStayRequestsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var limit = Math.Clamp(query.Limit <= 0 ? 50 : query.Limit, 1, MaxLimit);
        var (before, beforeId) = Cursor.Parse(query.Cursor);
        var rows = await stays.List(query.TenantId, new StayRequestFilter(query.Status, before, beforeId, limit + 1), ct);
        var items = rows.Take(limit).ToList();
        return new StayRequestPage(items, rows.Count > limit ? Cursor.Format(items[^1].RequestedAt, items[^1].Id) : null);
    }
}

public sealed record ListWorkItemsQuery(TenantId TenantId, WorkItemStatus? Status, string? Cursor, int Limit);

public sealed record WorkItemPage(IReadOnlyList<WorkItemView> Items, string? NextCursor);

public sealed class ListWorkItemsHandler(IWorkItemRepository items) : IQueryHandler<ListWorkItemsQuery, WorkItemPage>
{
    public const int MaxLimit = 100;

    public async Task<WorkItemPage> Handle(ListWorkItemsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var limit = Math.Clamp(query.Limit <= 0 ? 50 : query.Limit, 1, MaxLimit);
        var (before, beforeId) = Cursor.Parse(query.Cursor);
        var rows = await items.List(query.TenantId, new WorkItemFilter(query.Status, before, beforeId, limit + 1), ct);
        var page = rows.Take(limit).ToList();
        return new WorkItemPage(page, rows.Count > limit ? Cursor.Format(page[^1].CreatedAt, page[^1].Id) : null);
    }
}

public sealed record CompleteWorkItemCommand(TenantId TenantId, Guid WorkItemId, AuditContext Audit);

public sealed class CompleteWorkItemHandler(IWorkItemRepository items, IAssistantUnitOfWork unitOfWork, IClock clock) : ICommandHandler<CompleteWorkItemCommand>
{
    public async Task<Result> Handle(CompleteWorkItemCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = await items.Get(command.TenantId, command.WorkItemId, ct);
        if (item is null)
        {
            return AssistantErrors.WorkItemNotFound;
        }

        var done = item.Complete(command.Audit.Actor, clock.UtcNow);
        if (done.IsFailure)
        {
            return done;
        }

        items.SaveCompletion(item);
        await unitOfWork.Commit(ct);
        return Result.Success();
    }
}

internal static class Cursor
{
    public static (DateTimeOffset? Before, Guid? BeforeId) Parse(string? cursor)
    {
        var parts = cursor?.Split('.', 2);
        return parts is { Length: 2 } && long.TryParse(parts[0], CultureInfo.InvariantCulture, out var ticks) && Guid.TryParse(parts[1], out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : (null, null);
    }

    public static string Format(DateTimeOffset at, Guid id) => $"{at.UtcTicks}.{id}";
}
