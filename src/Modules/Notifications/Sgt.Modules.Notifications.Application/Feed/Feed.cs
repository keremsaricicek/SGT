using Sgt.BuildingBlocks;
using Sgt.Modules.Notifications.Application.Ports;
using Sgt.Modules.Notifications.Domain;

namespace Sgt.Modules.Notifications.Application.Feed;

/// <summary>Kullanıcının hedef izinlerini (yalnız bildirimlerde geçen kodlar için) çözer.</summary>
public sealed class VisibilityResolver(INotificationStore store, IPermissionChecker permissions)
{
    public async Task<IReadOnlyCollection<string>> Granted(TenantId tenantId, UserId user, CancellationToken ct)
    {
        var granted = new List<string>();
        foreach (var code in await store.TargetPermissions(tenantId, ct))
        {
            if (await permissions.HasPermission(tenantId, user, code, ct))
            {
                granted.Add(code);
            }
        }

        return granted;
    }

    public static bool CanSee(Notification n, UserId user, IReadOnlyCollection<string> granted) =>
        n.TargetUser is { } target ? target == user : n.TargetPermission is null || granted.Contains(n.TargetPermission);
}

public sealed record NotificationView(Guid Id, string Kind, string Severity, string Title, string Body, DateTimeOffset CreatedAt, bool IsRead);

/// <summary>NextBeforeAt/NextBeforeId: sonraki sayfa imleci; son sayfada null.</summary>
public sealed record NotificationPage(IReadOnlyList<NotificationView> Items, DateTimeOffset? NextBeforeAt, Guid? NextBeforeId);

public sealed record ListNotificationsQuery(TenantId TenantId, UserId User, bool UnreadOnly, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed class ListNotificationsHandler(INotificationStore store, VisibilityResolver visibility) : IQueryHandler<ListNotificationsQuery, NotificationPage>
{
    private const int MaxTake = 100;

    public async Task<NotificationPage> Handle(ListNotificationsQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var take = Math.Clamp(query.Take, 1, MaxTake);
        var granted = await visibility.Granted(query.TenantId, query.User, ct);
        var rows = await store.Feed(query.TenantId, new FeedFilter(query.User, granted, query.UnreadOnly, query.BeforeAt, query.BeforeId, take + 1), ct);
        var page = rows.Take(take).ToList();
        var more = rows.Count > take;
        return new NotificationPage(
            page.Select(r => new NotificationView(r.Notification.Id, r.Notification.Kind, r.Notification.Severity.ToString(), r.Notification.Title, r.Notification.Body, r.Notification.CreatedAt, r.IsRead)).ToList(),
            more ? page[^1].Notification.CreatedAt : null,
            more ? page[^1].Notification.Id : null);
    }
}

public sealed record UnreadCountQuery(TenantId TenantId, UserId User);

public sealed class UnreadCountHandler(INotificationStore store, VisibilityResolver visibility) : IQueryHandler<UnreadCountQuery, int>
{
    public async Task<int> Handle(UnreadCountQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await store.UnreadCount(query.TenantId, query.User, await visibility.Granted(query.TenantId, query.User, ct), ct);
    }
}

public sealed record MarkReadCommand(TenantId TenantId, UserId User, Guid NotificationId);

/// <summary>Okundu işaretler (kullanıcı başına, idempotent). Kullanıcıya görünmeyen bildirim 404 (varlığı sızdırılmaz).</summary>
public sealed class MarkReadHandler(INotificationStore store, VisibilityResolver visibility, INotificationUnitOfWork unitOfWork, IClock clock) : ICommandHandler<MarkReadCommand>
{
    public async Task<Result> Handle(MarkReadCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var n = await store.Get(command.TenantId, command.NotificationId, ct);
        if (n is null || !VisibilityResolver.CanSee(n, command.User, await visibility.Granted(command.TenantId, command.User, ct)))
        {
            return NotificationErrors.NotFound;
        }

        if (await store.IsRead(command.TenantId, n.Id, command.User, ct))
        {
            return Result.Success();
        }

        store.MarkRead(command.TenantId, n.Id, command.User, clock.UtcNow);
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            // Aynı anda başka istek okundu işaretledi: sonuç aynı.
        }

        return Result.Success();
    }
}

public sealed record MarkAllReadCommand(TenantId TenantId, UserId User);

/// <summary>Görünür okunmamışların bir partisini (en çok 500) okundu yapar; kaç tane işaretlendiği döner.</summary>
public sealed class MarkAllReadHandler(INotificationStore store, VisibilityResolver visibility, INotificationUnitOfWork unitOfWork, IClock clock) : ICommandHandler<MarkAllReadCommand, int>
{
    private const int Batch = 500;

    public async Task<Result<int>> Handle(MarkAllReadCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var granted = await visibility.Granted(command.TenantId, command.User, ct);
        var unread = await store.Feed(command.TenantId, new FeedFilter(command.User, granted, true, null, null, Batch), ct);
        var now = clock.UtcNow;
        foreach (var item in unread)
        {
            store.MarkRead(command.TenantId, item.Notification.Id, command.User, now);
        }

        if (unread.Count > 0)
        {
            try
            {
                await unitOfWork.Commit(ct);
            }
            catch (ConcurrencyConflictException)
            {
                return Result.Success(0);
            }
        }

        return Result.Success(unread.Count);
    }
}
