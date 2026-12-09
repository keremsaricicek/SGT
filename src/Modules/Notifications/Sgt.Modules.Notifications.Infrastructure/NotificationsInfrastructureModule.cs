using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Infrastructure.Messaging;
using Sgt.Modules.Loyalty.Contracts;
using Sgt.Modules.Notifications.Application.Feed;
using Sgt.Modules.Notifications.Application.Intake;
using Sgt.Modules.Notifications.Application.Ports;
using Sgt.Modules.Notifications.Contracts;
using Sgt.Modules.Notifications.Infrastructure.Persistence;
using Sgt.Modules.Slot.Contracts;

namespace Sgt.Modules.Notifications.Infrastructure;

public static class NotificationsInfrastructureModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<NotificationsDbContext>(o => o
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", NotificationsDbContext.Schema))
            .UseSnakeCaseNamingConvention());

        services.AddOutbox<NotificationsDbContext>("Notifications");
        services.AddIntegrationEventType<NotificationAnnouncedV1>();
        services.AddIntegrationEventType<NotificationRequestedV1>();
        services.AddIntegrationEventType<DirectCompChangedV1>();
        services.AddIntegrationEventType<SlotDropCountedV1>();
        services.AddIntegrationEventType<ProgressiveJackpotHitV1>();

        services.AddScoped<INotificationStore, NotificationStore>();
        services.AddScoped<INotificationOutbox, NotificationOutbox>();
        services.AddScoped<INotificationInbox, NotificationInbox>();
        services.AddScoped<INotificationUnitOfWork, NotificationUnitOfWork>();
        services.AddScoped<NotificationIntake>();
        services.AddScoped<VisibilityResolver>();

        services.AddScoped<IIntegrationEventHandler<NotificationRequestedV1>, NotificationRequestedConsumer>();
        services.AddScoped<IIntegrationEventHandler<DirectCompChangedV1>, CompPendingConsumer>();
        services.AddScoped<IIntegrationEventHandler<SlotDropCountedV1>, DropVarianceConsumer>();
        services.AddScoped<IIntegrationEventHandler<ProgressiveJackpotHitV1>, ProgressiveHitConsumer>();

        services.AddScoped<ICommandHandler<AnnounceCommand, Guid>, AnnounceHandler>();
        services.AddScoped<ICommandHandler<MarkReadCommand>, MarkReadHandler>();
        services.AddScoped<ICommandHandler<MarkAllReadCommand, int>, MarkAllReadHandler>();
        services.AddScoped<IQueryHandler<ListNotificationsQuery, NotificationPage>, ListNotificationsHandler>();
        services.AddScoped<IQueryHandler<UnreadCountQuery, int>, UnreadCountHandler>();
        return services;
    }

    public static Task MigrateNotificationsDatabase(this IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetRequiredService<NotificationsDbContext>().Database.MigrateAsync(ct);
    }
}
