using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Notifications.Application.Ports;
using Sgt.Modules.Notifications.Domain;

namespace Sgt.Modules.Notifications.Infrastructure.Persistence;

internal sealed class NotificationStore(NotificationsDbContext db) : INotificationStore
{
    public async Task<Notification?> Get(TenantId tenantId, Guid id, CancellationToken ct)
    {
        var row = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Id == id, ct);
        return row is null ? null : ToDomain(row);
    }

    public async Task<Notification?> FindBySource(TenantId tenantId, string kind, string sourceKey, CancellationToken ct)
    {
        var row = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(r => r.TenantId == tenantId.Value && r.Kind == kind && r.SourceKey == sourceKey, ct);
        return row is null ? null : ToDomain(row);
    }

    public void Add(Notification n) => db.Notifications.Add(new NotificationRow
    {
        TenantId = n.TenantId.Value, Id = n.Id, Kind = n.Kind, Severity = n.Severity.ToString(), Title = n.Title, Body = n.Body,
        TargetUserId = n.TargetUser?.Value, TargetPermission = n.TargetPermission, SourceKey = n.SourceKey, CreatedAt = n.CreatedAt,
    });

    public async Task<IReadOnlyList<string>> TargetPermissions(TenantId tenantId, CancellationToken ct) =>
        await db.Notifications.AsNoTracking().Where(r => r.TenantId == tenantId.Value && r.TargetPermission != null).Select(r => r.TargetPermission!).Distinct().ToListAsync(ct);

    public async Task<IReadOnlyList<FeedItem>> Feed(TenantId tenantId, FeedFilter f, CancellationToken ct)
    {
        var user = f.User.Value;
        var perms = f.GrantedPermissions.ToList();
        var query = Visible(tenantId.Value, user, perms);
        if (f.UnreadOnly)
        {
            query = query.Where(n => !db.Reads.Any(r => r.TenantId == n.TenantId && r.NotificationId == n.Id && r.UserId == user));
        }

        if (f.BeforeAt is { } at && f.BeforeId is { } bid)
        {
            query = query.Where(n => n.CreatedAt < at || (n.CreatedAt == at && n.Id.CompareTo(bid) < 0));
        }

        var rows = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(f.Take)
            .Select(n => new { Row = n, IsRead = db.Reads.Any(r => r.TenantId == n.TenantId && r.NotificationId == n.Id && r.UserId == user) }).ToListAsync(ct);
        return rows.Select(x => new FeedItem(ToDomain(x.Row), x.IsRead)).ToList();
    }

    public Task<int> UnreadCount(TenantId tenantId, UserId userId, IReadOnlyCollection<string> grantedPermissions, CancellationToken ct)
    {
        var user = userId.Value;
        return Visible(tenantId.Value, user, grantedPermissions.ToList())
            .CountAsync(n => !db.Reads.Any(r => r.TenantId == n.TenantId && r.NotificationId == n.Id && r.UserId == user), ct);
    }

    public Task<bool> IsRead(TenantId tenantId, Guid notificationId, UserId user, CancellationToken ct) =>
        db.Reads.AnyAsync(r => r.TenantId == tenantId.Value && r.NotificationId == notificationId && r.UserId == user.Value, ct);

    public void MarkRead(TenantId tenantId, Guid notificationId, UserId user, DateTimeOffset at) =>
        db.Reads.Add(new NotificationReadRow { TenantId = tenantId.Value, NotificationId = notificationId, UserId = user.Value, ReadAt = at });

    private IQueryable<NotificationRow> Visible(Guid tenant, Guid user, List<string> perms) =>
        db.Notifications.AsNoTracking().Where(n => n.TenantId == tenant
            && (n.TargetUserId == user || (n.TargetUserId == null && (n.TargetPermission == null || perms.Contains(n.TargetPermission)))));

    private static Notification ToDomain(NotificationRow r) => Notification.Restore(
        r.Id, new TenantId(r.TenantId), r.Kind, Enum.Parse<NotificationSeverity>(r.Severity), r.Title, r.Body,
        r.TargetUserId is { } u ? new UserId(u) : null, r.TargetPermission, r.SourceKey, r.CreatedAt);
}

internal sealed class NotificationOutbox(NotificationsDbContext db, IntegrationEventSerializer serializer) : INotificationOutbox
{
    public void Add(IIntegrationEvent integrationEvent) => db.Set<OutboxMessage>().Add(serializer.ToOutbox(integrationEvent));
}

internal sealed class NotificationInbox(NotificationsDbContext db, IClock clock) : EfInbox<NotificationsDbContext>(db, clock), INotificationInbox;

internal sealed class NotificationUnitOfWork(NotificationsDbContext db) : INotificationUnitOfWork
{
    public async Task Commit(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConcurrencyConflictException("Aynı kayıt aynı anda başka bir istekle eklendi.", e);
        }
    }
}

internal sealed class DesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseNpgsql("Host=localhost", o => o.MigrationsHistoryTable("__ef_migrations", NotificationsDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
}
