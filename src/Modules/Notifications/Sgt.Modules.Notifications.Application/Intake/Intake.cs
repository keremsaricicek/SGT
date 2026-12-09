using Sgt.BuildingBlocks;
using Sgt.Modules.Notifications.Application.Ports;
using Sgt.Modules.Notifications.Contracts;
using Sgt.Modules.Notifications.Domain;

namespace Sgt.Modules.Notifications.Application.Intake;

/// <summary>
/// Bir olaydan bildirim üretir. Aynı olay iki kez işlenmez (inbox) ve aynı (tür, SourceKey) için ikinci bildirim yazılmaz.
/// Geçersiz içerik hata fırlatır (outbox yeniden dener, sonunda operatöre düşer).
/// </summary>
public sealed class NotificationIntake(INotificationStore store, INotificationInbox inbox, INotificationUnitOfWork unitOfWork, IClock clock)
{
    public async Task Accept(NotificationRequestedV1 e, string handlerName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (await inbox.AlreadyProcessed(e.EventId, handlerName, ct))
        {
            return;
        }

        var kind = (e.Kind ?? string.Empty).Trim().ToUpperInvariant();
        var key = (e.SourceKey ?? string.Empty).Trim();
        if (await store.FindBySource(e.TenantId, kind, key, ct) is null)
        {
            var n = Notification.Create(Guid.NewGuid(), e.TenantId, e.Kind, e.Severity, e.Title, e.Body, e.TargetUserId, e.TargetPermission, e.SourceKey, clock.UtcNow);
            if (n.IsFailure)
            {
                throw new InvalidOperationException($"Bildirim üretilemedi: {n.Error.Code}");
            }

            store.Add(n.Value);
        }

        inbox.MarkProcessed(e.EventId, handlerName);
        await unitOfWork.Commit(ct);
    }
}

public sealed class NotificationRequestedConsumer(NotificationIntake intake) : IIntegrationEventHandler<NotificationRequestedV1>
{
    public Task Handle(NotificationRequestedV1 integrationEvent, CancellationToken ct) => intake.Accept(integrationEvent, nameof(NotificationRequestedConsumer), ct);
}

public sealed record AnnounceCommand(TenantId TenantId, Guid AnnouncementId, string Severity, string Title, string Body, AuditContext Audit);

/// <summary>Elle tesis geneli duyuru. AnnouncementId idempotency anahtarıdır: aynı içerik = aynı kimlik, farklı içerik 409.</summary>
public sealed class AnnounceHandler(INotificationStore store, INotificationOutbox outbox, INotificationUnitOfWork unitOfWork, IClock clock) : ICommandHandler<AnnounceCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AnnounceCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = clock.UtcNow;
        var n = Notification.Create(
            command.AnnouncementId, command.TenantId, NotificationKinds.Announcement, command.Severity, command.Title, command.Body, null, null, command.AnnouncementId.ToString(), now);
        if (n.IsFailure)
        {
            return n.Error;
        }

        if (await store.Get(command.TenantId, command.AnnouncementId, ct) is { } existing)
        {
            return existing.SameContent(command.Title, command.Body, n.Value.Severity) ? existing.Id : NotificationErrors.DuplicateMismatch;
        }

        store.Add(n.Value);
        outbox.Add(new NotificationAnnouncedV1(Guid.NewGuid(), command.Audit.CorrelationId, now, command.TenantId, command.Audit, n.Value.Id, n.Value.Severity.ToString()));
        try
        {
            await unitOfWork.Commit(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return NotificationErrors.DuplicateMismatch;
        }

        return n.Value.Id;
    }
}
