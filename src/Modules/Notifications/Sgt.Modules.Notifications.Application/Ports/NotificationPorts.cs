using Sgt.BuildingBlocks;
using Sgt.Modules.Notifications.Domain;

namespace Sgt.Modules.Notifications.Application.Ports;

/// <summary>Kullanıcıya görünür bildirim süzgeci: kendisine hedefli + (izin hedefli ve izni olan) + tesis geneli. Süzgeç SQL'de uygulanır.</summary>
public sealed record FeedFilter(UserId User, IReadOnlyCollection<string> GrantedPermissions, bool UnreadOnly, DateTimeOffset? BeforeAt, Guid? BeforeId, int Take);

public sealed record FeedItem(Notification Notification, bool IsRead);

public interface INotificationStore
{
    Task<Notification?> Get(TenantId tenantId, Guid id, CancellationToken ct);

    Task<Notification?> FindBySource(TenantId tenantId, string kind, string sourceKey, CancellationToken ct);

    void Add(Notification notification);

    /// <summary>Tenant'ta izin hedefli bildirimlerdeki ayrık izin kodları (kullanıcının izinleri bunlar için sorulur).</summary>
    Task<IReadOnlyList<string>> TargetPermissions(TenantId tenantId, CancellationToken ct);

    Task<IReadOnlyList<FeedItem>> Feed(TenantId tenantId, FeedFilter filter, CancellationToken ct);

    Task<int> UnreadCount(TenantId tenantId, UserId user, IReadOnlyCollection<string> grantedPermissions, CancellationToken ct);

    Task<bool> IsRead(TenantId tenantId, Guid notificationId, UserId user, CancellationToken ct);

    void MarkRead(TenantId tenantId, Guid notificationId, UserId user, DateTimeOffset at);
}

public interface INotificationOutbox
{
    void Add(IIntegrationEvent integrationEvent);
}

public interface INotificationUnitOfWork : IUnitOfWork
{
}

public interface INotificationInbox : IInbox
{
}
